using Bunit;
using Klyroo.Form.Dynamic;
using Klyroo.Form.Internal;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// A field keeps its component, and so its elements and the focus in them, when a field above it appears or disappears.
public sealed class FieldIdentityTests : BunitContext
{
    public FieldIdentityTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // The field views in the order of the form: company (when shown), email, business.
    private static FieldNodeView[] Views(IRenderedComponent<KlyDynamicFormEngine> cut) =>
        [.. cut.FindComponents<FieldNodeView>().Select(v => v.Instance)];

    [Fact]
    public void A_field_keeps_its_component_when_a_field_above_it_appears_and_disappears()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "identity",
            Fields =
            [
                new DynamicFieldSchema { Key = "company", Label = "Company", VisibleWhen = f => f.GetValue<bool>("business") },
                new DynamicFieldSchema { Key = "email", Label = "Email" },
                new DynamicFieldSchema { Key = "business", Label = "Business", Kind = FormFieldKind.Checkbox },
            ],
        });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(c => c.Form, form));
        var email = Views(cut)[0];

        cut.InvokeAsync(() => form.SetValue("business", true));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-form-field=company]")));
        Assert.Same(email, Views(cut)[1]);

        cut.InvokeAsync(() => form.SetValue("business", false));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-form-field=company]")));
        Assert.Same(email, Views(cut)[0]);
    }
}
