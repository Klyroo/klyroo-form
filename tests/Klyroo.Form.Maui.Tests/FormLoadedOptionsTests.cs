using Klyroo.Form.Dynamic;
using Klyroo.UI.Maui;
using Microsoft.Maui.Controls;

namespace Klyroo.Form.Maui.Tests;

// Options that are loaded and computed fields, as the native controls show them.
public class FormLoadedOptionsTests
{
    private static readonly IReadOnlyList<FormOptionItem> Cities = [new("paris", "Paris") { Group = "North" }, new("lyon", "Lyon") { Group = "South" }];

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(FormFieldKind.Select)]
    [InlineData(FormFieldKind.Radio)]
    public async Task A_field_says_that_its_options_load_and_shows_them_when_they_are_there(FormFieldKind kind)
    {
        var source = new TaskCompletionSource<IReadOnlyList<FormOptionItem>>();
        var engine = FormKit.Engine(FormKit.Schema(new DynamicFieldSchema { Key = "city", Label = "City", Kind = kind, OptionsLoader = (_, _) => new(source.Task) }));
        var (line, text, retry) = engine.FieldView("city").OptionsLine;

        Assert.True(line!.IsVisible);
        Assert.Equal("Loading options…", text!.Text);
        Assert.False(retry!.IsVisible);

        source.SetResult(Cities);
        await Until(() => !line.IsVisible);

        var schema = engine.EffectiveController!.Schema.Fields[0];
        Assert.Equal(["Paris", "Lyon"], engine.EffectiveController.GetFieldOptions(schema).Select(o => o.Label));
        if (kind == FormFieldKind.Radio) Assert.Equal(2, engine.ControlOf("city").Inner.Views<KlyRadioGroup>().Count());
    }

    [Fact]
    public async Task A_failed_load_shows_a_button_that_loads_again()
    {
        var calls = 0;
        var engine = FormKit.Engine(FormKit.Schema(new DynamicFieldSchema
        {
            Key = "city",
            Kind = FormFieldKind.Select,
            OptionsLoader = (_, _) => ++calls == 1 ? throw new HttpRequestException("down") : ValueTask.FromResult(Cities),
        }));
        var (line, text, retry) = engine.FieldView("city").OptionsLine;
        Assert.True(line!.IsVisible);
        Assert.Equal("The options could not be loaded.", text!.Text);
        Assert.Equal("Try again", retry!.Text);
        Assert.True(retry.IsVisible);

        retry.SendClicked();
        await Until(() => !line.IsVisible);

        Assert.Equal(2, calls);
    }

    [Fact]
    public void A_field_with_options_in_its_schema_has_no_line_for_them()
    {
        var engine = FormKit.Engine(FormKit.Schema(new DynamicFieldSchema { Key = "city", Kind = FormFieldKind.Select, Options = Cities }));

        Assert.Null(engine.FieldView("city").OptionsLine.Line);
    }

    [Fact]
    public void A_computed_text_is_read_only_and_follows_and_a_computed_switch_is_disabled()
    {
        var engine = FormKit.Engine(FormKit.Schema(
            new DynamicFieldSchema { Key = "first", DefaultValue = "Ada" },
            new DynamicFieldSchema { Key = "greeting", Computed = f => $"Hello {f.GetValue<string>("first")}" },
            new DynamicFieldSchema { Key = "long", Kind = FormFieldKind.Switch, Computed = f => f.GetValue<string>("first")?.Length > 5 }));
        var entry = engine.ControlOf("greeting").Inner.Views<Entry>().First();

        Assert.Equal("Hello Ada", entry.Text);
        Assert.True(entry.IsReadOnly);
        Assert.True(engine.ControlOf("greeting").Inner.IsEnabled);
        Assert.False(engine.ControlOf("long").Inner.IsEnabled);

        engine.EffectiveController!.SetValue("first", "Augusta");

        Assert.Equal("Hello Augusta", entry.Text);
        Assert.Equal(true, engine.EffectiveController.GetValue("long"));
    }

    [Fact]
    public void The_schema_names_the_submit_button()
    {
        var engine = FormKit.Engine(new DynamicFormSchema { FormKey = "t", SubmitLabel = "Create account", Fields = [new DynamicFieldSchema { Key = "f" }] });

        Assert.Contains(engine.ShellView!.Views<KlyButton>(), b => b.Text == "Create account");
    }
}
