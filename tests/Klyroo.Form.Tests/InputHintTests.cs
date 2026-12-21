using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Login
{
    public string Email { get; set; } = "";

    public string Password { get; set; } = "";

    public string Code { get; set; } = "";
}

// Autocomplete and InputMode reach the input: browsers and password managers fill the right fields, and phones show the right keyboard.
public sealed class InputHintTests : BunitContext
{
    public InputHintTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void A_runtime_field_renders_its_autocomplete_and_inputmode()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "hints",
            Fields =
            [
                new DynamicFieldSchema { Key = "email", Label = "Email", Autocomplete = "email", InputMode = "email" },
                new DynamicFieldSchema { Key = "password", Label = "Password", Kind = FormFieldKind.Password, Autocomplete = "current-password" },
                new DynamicFieldSchema { Key = "qty", Label = "Quantity", Kind = FormFieldKind.Number, InputMode = "numeric" },
                new DynamicFieldSchema { Key = "address", Label = "Address", Kind = FormFieldKind.Textarea, Autocomplete = "street-address" },
                new DynamicFieldSchema { Key = "plain", Label = "Plain" },
            ],
        });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(c => c.Form, form));

        var email = cut.Find("[data-form-field=email] input");
        Assert.Equal("email", email.GetAttribute("autocomplete"));
        Assert.Equal("email", email.GetAttribute("inputmode"));
        Assert.Equal("current-password", cut.Find("[data-form-field=password] input").GetAttribute("autocomplete"));
        Assert.Equal("numeric", cut.Find("[data-form-field=qty] input").GetAttribute("inputmode"));
        Assert.Equal("street-address", cut.Find("[data-form-field=address] textarea").GetAttribute("autocomplete"));
        var plain = cut.Find("[data-form-field=plain] input");
        Assert.False(plain.HasAttribute("autocomplete"));
        Assert.False(plain.HasAttribute("inputmode"));
    }

    [Fact]
    public void The_typed_builder_sets_autocomplete_and_inputmode()
    {
        var schema = FormSchema.For<Login>(s =>
        {
            s.Field(m => m.Email, f => f.Autocomplete("username").InputMode("email"));
            s.Field(m => m.Password, f => f.AsPassword().Autocomplete("current-password"));
            s.Field(m => m.Code, f => f.InputMode("numeric").Autocomplete("one-time-code"));
        });
        var cut = Render<KlyFormEngine<Login>>(p => p.Add(c => c.Schema, schema));

        Assert.Equal("username", cut.Find("[data-form-field=Email] input").GetAttribute("autocomplete"));
        Assert.Equal("email", cut.Find("[data-form-field=Email] input").GetAttribute("inputmode"));
        Assert.Equal("current-password", cut.Find("[data-form-field=Password] input").GetAttribute("autocomplete"));
        Assert.Equal("numeric", cut.Find("[data-form-field=Code] input").GetAttribute("inputmode"));
        Assert.Equal("one-time-code", cut.Find("[data-form-field=Code] input").GetAttribute("autocomplete"));
    }
}
