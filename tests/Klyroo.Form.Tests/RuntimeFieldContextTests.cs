using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// What the rules, hooks and loaders of a runtime field receive, and the parts of the runtime controller that answer with a result.
public class RuntimeFieldContextTests
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private static DynamicFormController Orders(params DynamicFieldSchema[] columns)
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "order",
            Fields =
            [
                new DynamicFieldSchema { Key = "country", DefaultValue = "fr" },
                new DynamicFieldSchema { Key = "lines", Kind = FormFieldKind.ArrayList, Fields = columns },
            ],
        });
        form.AddArrayItem("lines");
        form.AddArrayItem("lines");
        return form;
    }

    [Fact]
    public void A_condition_of_a_column_reads_its_own_row()
    {
        var seen = new HashSet<(int Index, string? Kind)>();
        var note = new DynamicFieldSchema
        {
            Key = "note",
            DependsOnColumns = ["kind"],
            RequiredWhen = c =>
            {
                seen.Add((c.RowIndex, c.GetCell<string>("kind")));
                return c.GetCell<string>("kind") == "gift" && c.GetValue<string>("country") == "fr";
            },
        };
        var form = Orders(new DynamicFieldSchema { Key = "kind" }, note);
        form.SetArrayItemValue("lines", 1, "kind", "gift");

        Assert.False(form.Validate());

        Assert.Null(form.GetArrayItemError("lines", 0, "note"));
        Assert.NotNull(form.GetArrayItemError("lines", 1, "note"));
        Assert.Contains((0, null), seen);
        Assert.Contains((1, "gift"), seen);

        // The rule runs again when the column it names changes.
        form.SetArrayItemValue("lines", 1, "kind", "plain");
        Assert.Null(form.GetArrayItemError("lines", 1, "note"));
    }

    [Fact]
    public void A_change_hook_of_a_column_sets_another_cell_of_the_same_row()
    {
        var form = Orders(
            new DynamicFieldSchema { Key = "sku", OnChange = (value, c) => c.SetCell("label", $"Product {value}") },
            new DynamicFieldSchema { Key = "label" });

        form.SetArrayItemValue("lines", 1, "sku", "mug");

        var rows = form.GetArrayItems("lines");
        Assert.Null(rows[0]["label"]);
        Assert.Equal("Product mug", rows[1]["label"]);
    }

    [Fact]
    public async Task A_loader_of_a_column_reads_its_row_and_runs_again_for_another_value()
    {
        var calls = new List<string?>();
        var city = new DynamicFieldSchema
        {
            Key = "city",
            Kind = FormFieldKind.Select,
            DependsOnColumns = ["region"],
            OptionsLoader = (c, _) =>
            {
                calls.Add(c.GetCell<string>("region"));
                return ValueTask.FromResult<IReadOnlyList<FormOptionItem>>([new(c.GetCell<string>("region") + "-1", "One")]);
            },
        };
        var form = Orders(new DynamicFieldSchema { Key = "region" }, city);
        form.SetArrayItemValue("lines", 0, "region", "north");
        form.SetArrayItemValue("lines", 1, "region", "south");

        Assert.True(await form.LoadOptionsAsync(Ct));

        Assert.Contains("north", calls);
        Assert.Contains("south", calls);
    }

    [Fact]
    public void A_field_outside_a_list_has_no_row()
    {
        DynamicFieldContext? context = null;
        var form = new DynamicFormController(new DynamicFormSchema
        {
            Fields = [new DynamicFieldSchema { Key = "a", OnChange = (_, c) => { context = c; c.SetValue("b", "set"); } }, new DynamicFieldSchema { Key = "b" }],
        });

        form.SetValue("a", "x");

        Assert.Equal("set", form.GetValue("b"));
        Assert.Same(form, context!.Form);
        Assert.Null(context.Row);
        Assert.Equal(-1, context.RowIndex);
        Assert.Throws<InvalidOperationException>(() => context.GetCell<string>("b"));
        Assert.Throws<InvalidOperationException>(() => context.SetCell("b", "x"));
    }

    [Fact]
    public async Task Loading_options_says_whether_they_arrived()
    {
        var down = true;
        var city = new DynamicFieldSchema
        {
            Key = "city",
            Kind = FormFieldKind.Select,
            OptionsLoader = async (_, ct) =>
            {
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
                return down ? throw new HttpRequestException("down") : [new("paris", "Paris")];
            },
        };
        var form = new DynamicFormController(new DynamicFormSchema { Fields = [city] });

        Assert.False(await form.LoadOptionsAsync(Ct));
        Assert.IsType<HttpRequestException>(form.GetOptionsError(city));
        Assert.False(await form.ReloadOptionsAsync(city, Ct));

        down = false;
        Assert.True(await form.ReloadOptionsAsync(city, Ct));
        Assert.Null(form.GetOptionsError(city));
        Assert.True(await form.LoadOptionsAsync(Ct));
    }

    [Fact]
    public void Reset_goes_back_to_the_loaded_values_and_Reset_with_values_loads_others()
    {
        var form = new DynamicFormController(
            new DynamicFormSchema { Fields = [new DynamicFieldSchema { Key = "name", DefaultValue = "Default" }] },
            new Dictionary<string, object?> { ["name"] = "Ada" });
        form.SetValue("name", "Grace");

        form.Reset();
        Assert.Equal("Ada", form.GetValue("name"));
        Assert.False(form.IsDirty);

        form.Reset(new Dictionary<string, object?> { ["name"] = "Joan" });
        Assert.Equal("Joan", form.GetValue("name"));
        Assert.False(form.IsDirty);

        form.Reset(new Dictionary<string, object?>());
        Assert.Equal("Default", form.GetValue("name"));
    }

    [Fact]
    public async Task A_form_error_does_not_block_the_next_attempt_unless_it_says_so()
    {
        var form = new DynamicFormController(new DynamicFormSchema { Fields = [new DynamicFieldSchema { Key = "name" }] });
        form.SetFormError("The server is down");
        Assert.Equal(["The server is down"], form.FormErrors);

        Assert.True(await form.SubmitAsync(Ct));
        Assert.Empty(form.FormErrors);

        form.SetFormError("Locked by someone else", blocking: true);
        Assert.False(await form.SubmitAsync(Ct));
        Assert.Equal(["Locked by someone else"], form.FormErrors);
    }

    [Fact]
    public void Adding_a_row_to_a_list_the_schema_does_not_have_is_an_error()
    {
        var form = Orders(new DynamicFieldSchema { Key = "sku" });

        Assert.Throws<ArgumentException>(() => form.AddArrayItem("country"));
        Assert.Throws<ArgumentException>(() => form.AddArrayItem("nothing"));
    }

    [Fact]
    public void A_draft_of_a_later_format_is_refused()
    {
        var form = new DynamicFormController(new DynamicFormSchema { Fields = [new DynamicFieldSchema { Key = "name" }] });
        form.SetValue("name", "Ada");
        var json = form.ExportDraft().ToJson();

        Assert.Equal(0, FormDraft.FromJson(json).StepIndex);
        var error = Assert.Throws<FormatException>(() => FormDraft.FromJson(json.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal)));
        Assert.Contains("2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_button_receives_a_token_of_the_form()
    {
        var token = CancellationToken.None;
        var button = new DynamicFieldSchema { Key = "fill", Kind = FormFieldKind.Button, OnClick = (_, ct) => { token = ct; return Task.CompletedTask; } };
        var form = new DynamicFormController(new DynamicFormSchema { Fields = [button] });
        using var source = new CancellationTokenSource();

        Assert.True(await Internal.FormPostHandler.RunFieldActionAsync(form.Engine, "button|fill", source.Token));

        Assert.Equal(source.Token, token);
    }

    private sealed class Trip
    {
        public string? City { get; set; }

        public string? Region { get; set; }

        public string? Country { get; set; }
    }

    [Fact]
    public void A_nullable_text_member_takes_options_of_its_type()
    {
        IReadOnlyList<FormOption<string?>> cities = [new("paris", "Paris")];
        var fields = new List<FormItem<Trip>>();
        var schema = FormSchema.For<Trip>(s =>
        {
            fields.Add(s.Field(t => t.City, f => f.Options([new("paris", "Paris")])));
            fields.Add(s.Field(t => t.Region, f => f.Options(_ => cities)));
            fields.Add(s.Field(t => t.Country, f => f.OptionsAsync((_, _) => ValueTask.FromResult(cities))));
        });
        var form = new FormController<Trip>(schema, new Trip { City = "paris" });

        Assert.All(fields, field => Assert.Single(form.GetOptions(field)));
    }
}
