using Bunit;
using Klyroo.Form.Dynamic;
using Klyroo.UI;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The clear button of a control names the field it clears: a screen reader user tabbing through a form hears "Clear Email", not "Clear" after every input.
public sealed class ClearButtonTests : BunitContext
{
    public ClearButtonTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<KlyDynamicFormEngine> Render(KlyLocale locale)
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "clear",
            Fields =
            [
                new DynamicFieldSchema { Key = "email", Label = "Email", Clearable = true, DefaultValue = "ada@example.com" },
                new DynamicFieldSchema { Key = "note", Kind = FormFieldKind.Textarea, Clearable = true, DefaultValue = "Hi" },
            ],
        });
        return Render<KlyDynamicFormEngine>(p => p.AddCascadingValue(locale).Add(c => c.Form, form));
    }

    private static string? ClearLabel(IRenderedComponent<KlyDynamicFormEngine> cut, string field) =>
        cut.Find($"[data-form-field={field}] [data-slot=form-control-clear]").GetAttribute("aria-label");

    [Fact]
    public void The_clear_button_names_the_label_of_its_field()
    {
        var cut = Render(KlyLocales.En);

        Assert.Equal("Clear Email", ClearLabel(cut, "email"));
        Assert.Equal("Clear note", ClearLabel(cut, "note"));
    }

    [Fact]
    public void The_name_of_the_clear_button_follows_the_locale()
    {
        var cut = Render(KlyLocales.Fr);

        Assert.Equal("Effacer Email", ClearLabel(cut, "email"));
    }

    [Fact]
    public void Every_locale_names_the_field_in_its_clear_text()
    {
        foreach (var (code, texts) in FormLocales.Tables)
        {
            var text = texts.ClearField("Email");
            Assert.Contains("Email", text, StringComparison.Ordinal);
            if (code != "en") Assert.NotEqual(FormLocales.En.ClearField("Email"), text);
        }
    }
}
