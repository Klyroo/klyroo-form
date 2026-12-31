using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Quote
{
    public string Country { get; set; } = "FR";
    public List<QuoteLine> Lines { get; set; } = [];
}

public sealed class QuoteLine
{
    public string Product { get; set; } = "";
    public string? Size { get; set; }
    public int Quantity { get; set; } = 1;
    public int Maximum { get; set; } = 10;
    public string? Note { get; set; }
}

public sealed class Passwords
{
    public List<PasswordLine> Lines { get; set; } = [];
}

public sealed class PasswordLine
{
    public string Password { get; set; } = "";

    [Compare(nameof(Password))]
    public string Confirm { get; set; } = "";
}

// The conditions, options and rules of a column of a repeatable list are evaluated for each row, and what they find stays with the row.
public sealed class RowConditionTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public RowConditionTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class Handles
    {
        public FormField<Quote, string> Country = null!;
        public FormListField<Quote, QuoteLine> Lines = null!;
        public FormField<QuoteLine, string> Product = null!;
        public FormField<QuoteLine, string?> Size = null!;
        public FormField<QuoteLine, int> Quantity = null!;
        public FormField<QuoteLine, int> Maximum = null!;
        public FormField<QuoteLine, string?> Note = null!;
    }

    private static (FormSchema<Quote> Schema, Handles H) Declare(
        Action<FormCellBuilder<Quote, QuoteLine, string>, Handles>? product = null,
        Action<FormCellBuilder<Quote, QuoteLine, string?>, Handles>? size = null,
        Action<FormCellBuilder<Quote, QuoteLine, int>, Handles>? quantity = null,
        Action<FormCellBuilder<Quote, QuoteLine, string?>, Handles>? note = null)
    {
        var h = new Handles();
        var schema = FormSchema.For<Quote>(s =>
        {
            h.Country = s.Field(q => q.Country);
            h.Lines = s.List(q => q.Lines, row =>
            {
                h.Product = row.Field(l => l.Product, f => product?.Invoke(f, h));
                h.Size = row.Field(l => l.Size, f => size?.Invoke(f, h));
                h.Quantity = row.Field(l => l.Quantity, f => quantity?.Invoke(f, h));
                h.Maximum = row.Field(l => l.Maximum);
                h.Note = row.Field(l => l.Note, f => note?.Invoke(f, h));
            });
        });
        return (schema, h);
    }

    private static Quote Two() => new() { Lines = [new() { Product = "shirt", Size = "M" }, new() { Product = "mug", Size = "kept" }] };

    [Fact]
    public void A_cell_hidden_in_one_row_is_skipped_by_validation_and_by_the_write_of_that_row_only()
    {
        var (schema, h) = Declare(size: (f, h) => f.Required().VisibleWhen((row, _) => row.Get(h.Product) == "shirt"));
        var model = Two();
        var form = new FormController<Quote>(schema, model);
        form.Rows(h.Lines)[0].Set(h.Size, null);
        form.Rows(h.Lines)[1].Set(h.Size, null);

        Assert.False(form.Validate());
        Assert.Equal(["Lines[0].Size"], form.Errors.Keys);
        Assert.Equal([("Lines", 0, "Size")], form.GetErrorEntries().Select(e => (e.FieldKey!, e.RowIndex!.Value, e.ChildKey!)));

        form.Rows(h.Lines)[0].Set(h.Size, "L");
        Assert.True(form.Validate());
        form.ApplyTo(model);
        Assert.Equal("L", model.Lines[0].Size);
        // The hidden cell is not written: the member keeps what it had, and the value stays in the form.
        Assert.Equal("kept", model.Lines[1].Size);

        form.Rows(h.Lines)[1].Set(h.Product, "shirt");
        Assert.False(form.Validate());
        Assert.NotNull(form.Rows(h.Lines)[1].GetError(h.Size));
    }

    [Fact]
    public async Task An_error_of_a_cell_does_not_block_once_the_row_hides_it()
    {
        var (schema, h) = Declare(size: (f, h) => f.Required().VisibleWhen((row, _) => row.Get(h.Product) == "shirt"));
        var form = new FormController<Quote>(schema, new Quote { Lines = [new() { Product = "shirt" }] });
        Assert.False(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.True(form.HasBlockingErrors);

        form.Rows(h.Lines)[0].Set(h.Product, "mug");
        Assert.False(form.HasBlockingErrors);
        Assert.Empty(form.Errors);
        Assert.True(await form.SubmitAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Required_disabled_and_options_are_asked_for_each_row()
    {
        var (schema, h) = Declare(
            size: (f, h) => f
                .Required((row, _) => row.Get(h.Product) == "shirt", "Choose a size")
                .Options((row, form) => row.Get(h.Product) == "shirt" ? [new("M", "Medium"), new("L", form.Get(h.Country) == "FR" ? "Grand" : "Large")] : []),
            quantity: (f, h) => f.DisabledWhen((row, _) => row.Get(h.Product) == "mug", "One mug per order"));
        var form = new FormController<Quote>(schema, Two());
        var cut = Render<KlyFormEngine<Quote>>(p => p.Add(x => x.Form, form));

        var rows = cut.FindAll("[data-slot=form-array-item]");
        Assert.Equal(["Medium", "Grand"], rows[0].QuerySelectorAll("[data-child=Size] option").Select(o => o.TextContent.Trim()).Where(t => t is "Medium" or "Grand" or "Large"));
        Assert.DoesNotContain("Medium", rows[1].QuerySelector("[data-child=Size]")!.TextContent);
        Assert.Contains("*", rows[0].QuerySelector("[data-child=Size] label")!.TextContent);
        Assert.DoesNotContain("*", rows[1].QuerySelector("[data-child=Size] label")!.TextContent);
        Assert.False(rows[0].QuerySelector("[data-child=Quantity] input")!.HasAttribute("disabled"));
        Assert.True(rows[1].QuerySelector("[data-child=Quantity] input")!.HasAttribute("disabled"));
        Assert.Contains("One mug per order", rows[1].QuerySelector("[data-slot=form-array-cell-disabled-reason]")!.TextContent);
        Assert.Null(rows[0].QuerySelector("[data-slot=form-array-cell-disabled-reason]"));

        cut.InvokeAsync(() => form.Set(h.Country, "US"));
        Assert.Contains("Large", cut.FindAll("[data-slot=form-array-item]")[0].QuerySelector("[data-child=Size]")!.TextContent);

        form.Rows(h.Lines)[0].Set(h.Size, null);
        form.Rows(h.Lines)[1].Set(h.Size, null);
        Assert.False(form.Validate());
        Assert.Equal("Choose a size", form.Rows(h.Lines)[0].GetError(h.Size));
        Assert.Null(form.Rows(h.Lines)[1].GetError(h.Size));
    }

    [Fact]
    public void A_cell_shows_the_texts_of_its_column_and_ties_them_to_its_control()
    {
        var (schema, _) = Declare(note: (f, _) => f.Label("Note").Hint("Optional").Description("Printed on the label").Help("At most one line")
            .VisibleWhen((row, _) => row.Index == 1));
        var cut = Render<KlyFormEngine<Quote>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, Two()));

        var cell = Assert.Single(cut.FindAll("[data-child=Note]"));
        Assert.Contains("Optional", cell.TextContent);
        var ids = cell.QuerySelector("input")!.GetAttribute("aria-describedby")!.Split(' ');
        Assert.Equal(["Printed on the label", "At most one line"], ids.Select(id => cell.QuerySelector($"[id='{id}']")!.TextContent.Trim()));
    }

    [Fact]
    public void A_rule_reads_the_row_and_runs_again_when_a_column_it_depends_on_changes()
    {
        var (schema, h) = Declare(quantity: (f, h) => f.Rule((value, row, _) => value <= row.Get(h.Maximum), "Too many"));
        var second = FormSchema.For<Quote>(s =>
        {
            h.Lines = s.List(q => q.Lines, row =>
            {
                h.Maximum = row.Field(l => l.Maximum);
                h.Quantity = row.Field(l => l.Quantity, f => f.DependsOnColumns(h.Maximum).Rule((value, r, _) => value <= r.Get(h.Maximum), "Too many"));
            });
        });
        var form = new FormController<Quote>(second, new Quote { Lines = [new() { Quantity = 5 }, new() { Quantity = 5 }] });
        var rows = form.Rows(h.Lines);
        rows[0].Set(h.Quantity, 6, markTouched: true);
        rows[1].Set(h.Quantity, 6, markTouched: true);
        Assert.Null(rows[0].GetError(h.Quantity));

        rows[0].Set(h.Maximum, 3);
        Assert.Equal("Too many", rows[0].GetError(h.Quantity));
        Assert.Null(rows[1].GetError(h.Quantity));
        rows[0].Set(h.Maximum, 30);
        Assert.Null(rows[0].GetError(h.Quantity));

        Assert.False(new FormController<Quote>(schema, new Quote { Lines = [new() { Quantity = 11 }] }).Validate());
    }

    [Fact]
    public void A_change_hook_receives_the_row()
    {
        var (schema, h) = Declare(product: (f, h) => f.OnChange((value, row, _) => row.Set(h.Note, value + "!")));
        var form = new FormController<Quote>(schema, Two());
        form.Rows(h.Lines)[1].Set(h.Product, "cup");
        Assert.Equal([null, "cup!"], form.Rows(h.Lines).Select(r => r.Get(h.Note)));
    }

    [Fact]
    public void A_change_hook_may_remove_its_own_row()
    {
        var (schema, h) = Declare(quantity: (f, h) => f.OnChange((value, row, form) => { if (value == 0) form.RemoveRow(h.Lines, row.Index); }));
        var form = new FormController<Quote>(schema, Two());
        var row = form.Rows(h.Lines)[0];
        row.Set(h.Quantity, 0, markTouched: true);
        Assert.Equal(-1, row.Index);
        Assert.Equal("mug", Assert.Single(form.Rows(h.Lines)).Get(h.Product));
        Assert.Empty(form.Errors);
        // Nothing happens through the handle of a row that is gone.
        row.Set(h.Product, "ghost", markTouched: true);
        Assert.Null(row.GetError(h.Product));
        Assert.Equal("mug", Assert.Single(form.Rows(h.Lines)).Get(h.Product));
    }

    private static TBuilder Loud<TModel, TBuilder>(FormFieldBuilderBase<TModel, string, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, string, TBuilder> => field.Label("LOUD").MaxLength(3).Placeholder("!");

    [Fact]
    public void A_setting_written_on_the_base_builder_works_on_a_field_and_on_a_column()
    {
        var schema = FormSchema.For<Quote>(s =>
        {
            s.Field(q => q.Country, f => Loud(f).VisibleWhen(_ => true));
            s.List(q => q.Lines, row => row.Field(l => l.Product, f => Loud(f).VisibleWhen((_, _) => true)));
        });
        Assert.Equal("LOUD", schema.Node("Country").Label);
        var column = Assert.Single(schema.Node("Lines").Fields!);
        Assert.Equal(("LOUD", 3, "!"), (column.Label, column.MaxLength, column.Placeholder));
    }

    // An asynchronous rule on Product whose answers the test gives by hand, one per call.
    private sealed class Checks
    {
        public List<(string Value, FormRow<QuoteLine> Row, CancellationToken Token, TaskCompletionSource<string?> Answer)> Calls { get; } = [];

        public void On(FormCellBuilder<Quote, QuoteLine, string> field, Handles h) => field.RuleAsync(async (value, row, form, ct) =>
        {
            Assert.NotNull(form);
            var answer = new TaskCompletionSource<string?>();
            Calls.Add((value, row, ct, answer));
            return await answer.Task.WaitAsync(ct);
        }, TimeSpan.Zero);
    }

    [Fact]
    public void The_answer_of_an_async_rule_follows_its_row_when_a_row_above_is_removed()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On);
        var form = new FormController<Quote>(schema, new Quote { Lines = [new(), new(), new()] });
        var rows = form.Rows(h.Lines);
        rows[0].Set(h.Product, "a", markTouched: true);
        rows[1].Set(h.Product, "b", markTouched: true);
        rows[2].Set(h.Product, "c", markTouched: true);
        Assert.Equal(["a", "b", "c"], checks.Calls.Select(c => c.Value));
        Assert.True(form.Engine.IsValidating("Lines[2].Product"));

        form.RemoveRow(h.Lines, 0);
        Assert.True(checks.Calls[0].Token.IsCancellationRequested);
        Assert.False(checks.Calls[1].Token.IsCancellationRequested);
        Assert.False(form.Engine.IsValidating("Lines[2].Product"));

        checks.Calls[1].Answer.SetResult("b is taken");
        checks.Calls[2].Answer.SetResult(null);
        Assert.Equal("b is taken", rows[1].GetError(h.Product));
        Assert.Equal(0, rows[1].Index);
        Assert.Equal(["Lines[0].Product"], form.Errors.Keys);
        Assert.False(form.HasPendingValidation);
        // The answers are known for the values: nothing runs again.
        Assert.False(form.Validate());
        Assert.Equal(3, checks.Calls.Count);
    }

    [Fact]
    public void Moving_a_row_takes_its_errors_and_its_running_checks_with_it()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On, size: (f, _) => f.Required());
        var form = new FormController<Quote>(schema, new Quote { Lines = [new(), new(), new()] });
        var rows = form.Rows(h.Lines);
        rows[2].Set(h.Product, "c", markTouched: true);
        rows[0].Set(h.Size, null, markTouched: true);
        form.Engine.SetError("Lines[1].Note", "from the server");

        form.MoveRow(h.Lines, 2, 0);
        Assert.Equal([1, 2, 0], rows.Select(r => r.Index));
        Assert.True(form.Engine.IsValidating("Lines[0].Product"));
        checks.Calls[0].Answer.SetResult("taken");
        Assert.Equal(["Lines[0].Product", "Lines[1].Size", "Lines[2].Note"], form.Errors.Keys.Order());

        form.MoveRow(h.Lines, 0, 2);
        Assert.Equal(["Lines[0].Size", "Lines[1].Note", "Lines[2].Product"], form.Errors.Keys.Order());
        form.MoveRow(h.Lines, 0, 3);
        form.MoveRow(h.Lines, -1, 0);
        Assert.Equal([0, 1, 2], rows.Select(r => r.Index));
    }

    [Fact]
    public async Task Submitting_waits_for_the_async_rules_of_every_visible_cell()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: (f, h) => { checks.On(f, h); f.VisibleWhen((row, _) => row.Index != 1); });
        var form = new FormController<Quote>(schema, new Quote { Lines = [new() { Product = "a" }, new() { Product = "hidden" }, new() { Product = "c" }] });

        var submit = form.SubmitAsync(TestContext.Current.CancellationToken);
        Assert.False(submit.IsCompleted);
        Assert.Equal(["a", "c"], checks.Calls.Select(c => c.Value));
        checks.Calls[0].Answer.SetResult(null);
        checks.Calls[1].Answer.SetResult("taken");
        Assert.False(await submit);
        Assert.Equal("taken", form.Rows(h.Lines)[2].GetError(h.Product));

        form.Rows(h.Lines)[2].Set(h.Product, "d");
        submit = form.SubmitAsync(TestContext.Current.CancellationToken);
        checks.Calls[^1].Answer.SetResult(null);
        Assert.True(await submit);
        Assert.Equal(["a", "c", "d"], checks.Calls.Select(c => c.Value));
    }

    [Fact]
    public async Task Removing_a_row_during_a_submission_drops_its_check_and_the_submission_goes_on()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On);
        var form = new FormController<Quote>(schema, new Quote { Lines = [new() { Product = "a" }, new() { Product = "b" }] });
        var submit = form.SubmitAsync(TestContext.Current.CancellationToken);
        form.RemoveRow(h.Lines, 0);
        checks.Calls[1].Answer.SetResult(null);
        Assert.True(await submit);
        Assert.False(form.HasPendingValidation);
        Assert.Equal("b", Assert.Single(form.CreateModel().Lines).Product);
    }

    [Fact]
    public void A_reset_or_a_new_list_cancels_the_checks_of_its_rows()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On);
        var form = new FormController<Quote>(schema, new Quote { Lines = [new()] });
        form.Rows(h.Lines)[0].Set(h.Product, "a", markTouched: true);
        form.ResetField(h.Lines);
        Assert.True(checks.Calls[0].Token.IsCancellationRequested);

        form.Rows(h.Lines)[0].Set(h.Product, "b", markTouched: true);
        form.Set(h.Lines, [new QuoteLine { Product = "b" }]);
        Assert.True(checks.Calls[1].Token.IsCancellationRequested);
        Assert.False(form.HasPendingValidation);
        Assert.Empty(form.Errors);
    }

    [Fact]
    public void A_cell_shows_that_its_async_rule_runs()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On);
        var form = new FormController<Quote>(schema, new Quote { Lines = [new(), new()] });
        var cut = Render<KlyFormEngine<Quote>>(p => p.Add(x => x.Form, form));
        cut.InvokeAsync(() => form.Rows(h.Lines)[1].Set(h.Product, "a", markTouched: true));

        Assert.Equal([null, "true"], cut.FindAll("[data-child=Product]").Select(c => c.GetAttribute("aria-busy")));
        cut.InvokeAsync(() => checks.Calls[0].Answer.SetResult("taken"));
        Assert.Equal([null, null], cut.FindAll("[data-child=Product]").Select(c => c.GetAttribute("aria-busy")));
        Assert.Equal("taken", cut.Find("[data-slot=form-array-cell-error]").TextContent);
    }

    [Fact]
    public void A_listener_is_told_the_new_path_of_a_check_when_its_row_moves()
    {
        var checks = new Checks();
        var (schema, h) = Declare(product: checks.On);
        var form = new FormController<Quote>(schema, new Quote { Lines = [new(), new()] });
        var told = new List<(string Path, bool? Running)>();
        form.Engine.AsyncCheckChanged += (path, outcome) => told.Add((path, outcome is null ? null : !outcome.IsCompleted));
        form.Rows(h.Lines)[1].Set(h.Product, "b", markTouched: true);
        Assert.Equal(("Lines[1].Product", true), told[^1]);

        told.Clear();
        form.RemoveRow(h.Lines, 0);
        Assert.Equal([("Lines[1].Product", false), ("Lines[0].Product", true)], told);
    }

    [Fact]
    public void Posted_options_are_checked_against_the_row_they_are_posted_in()
    {
        var (schema, h) = Declare(size: (f, h) => f.Options((row, _) => row.Get(h.Product) == "shirt" ? [new("M", "Medium")] : [new("XS", "Tiny")]));
        var form = new FormController<Quote>(schema, new Quote());
        FormPostBinder.Bind(form.Engine, new FormPostData
        {
            Values = new Dictionary<string, string[]> { ["Lines"] = [""] },
            Rows = new Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>
            {
                ["Lines"] = new()
                {
                    [0] = new() { ["Size"] = ["M"], ["Product"] = ["shirt"] },
                    [1] = new() { ["Size"] = ["M"], ["Product"] = ["mug"] },
                },
            },
        }, CultureInfo.InvariantCulture);

        Assert.Equal(["M", null], form.Rows(h.Lines).Select(r => r.Get(h.Size)));
        Assert.Equal(["Lines[1].Size"], form.Errors.Keys);
    }

    [Fact]
    public async Task The_async_rules_of_a_column_of_a_runtime_form_run_for_each_row()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "runtime",
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "lines",
                    Kind = FormFieldKind.ArrayList,
                    Fields = [new DynamicFieldSchema { Key = "sku", AsyncValidators = [new DynamicAsyncValidatorRule("known", (value, _, _) => ValueTask.FromResult(value is "bad" ? "Unknown" : null))] }],
                },
            ],
        }, new Dictionary<string, object?> { ["lines"] = new List<Dictionary<string, object?>> { new() { ["sku"] = "bad" }, new() { ["sku"] = "good" } } });
        Assert.False(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.Equal(["lines[0].sku"], form.Errors.Keys);
        form.MoveArrayItem("lines", 0, 1);
        Assert.Equal(["lines[1].sku"], form.Errors.Keys);
    }

    [Fact]
    public void Compare_on_a_column_compares_the_cells_of_one_row()
    {
        FormListField<Passwords, PasswordLine> lines = null!;
        FormField<PasswordLine, string> password = null!, confirm = null!;
        var schema = FormSchema.For<Passwords>(s =>
        {
            s.UseDataAnnotations();
            lines = s.List(p => p.Lines, row =>
            {
                password = row.Field(l => l.Password);
                confirm = row.Field(l => l.Confirm);
            });
        });
        var form = new FormController<Passwords>(schema, new Passwords { Lines = [new() { Password = "a", Confirm = "a" }, new() { Password = "b", Confirm = "c" }] });
        Assert.False(form.Validate());
        Assert.Equal(["Lines[1].Confirm"], form.Errors.Keys);
        form.Rows(lines)[1].Set(password, "c");
        Assert.Empty(form.Errors);
        form.Rows(lines)[0].Set(password, "z");
        Assert.Equal(["Lines[0].Confirm"], form.Errors.Keys);
    }
}
