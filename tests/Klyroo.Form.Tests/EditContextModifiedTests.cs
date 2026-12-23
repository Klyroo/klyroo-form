using System.Linq.Expressions;
using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// A form tied to a Blazor EditContext reports the values its own controls change with NotifyFieldChanged, as the inputs of Blazor do, so IsModified,
// OnFieldChanged and the "modified" class follow it; a change an input reports itself is not reported twice, and a reset of the form is unmodified.
public sealed class EditContextModifiedTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public EditContextModifiedTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<KlyFormEngine<Purchase>> RenderPurchase(Purchase model, RenderFragment? content = null) =>
        Render<KlyFormEngine<Purchase>>(p => p
            .Add(x => x.Schema, PurchaseForm.Create())
            .Add(x => x.Model, model)
            .Add(x => x.CascadeEditContext, true)
            .Add(x => x.ChildContent, content));

    // The reports wait for the work in progress on the dispatcher: read the edit context on the dispatcher once it has run.
    private async Task<T> Settled<T>(Func<T> read)
    {
        await Renderer.Dispatcher.InvokeAsync(() => { });
        await Task.Delay(20, Ct);
        return await Renderer.Dispatcher.InvokeAsync(read);
    }

    private static List<FieldIdentifier> Record(EditContext editContext)
    {
        var changes = new List<FieldIdentifier>();
        editContext.OnFieldChanged += (_, e) => changes.Add(e.FieldIdentifier);
        return changes;
    }

    [Fact]
    public async Task Typing_in_a_field_of_the_form_marks_its_member_modified()
    {
        var model = PurchaseForm.Sample();
        var cut = RenderPurchase(model);
        var editContext = cut.Instance.EffectiveEditContext!;
        var customer = FieldIdentifier.Create(() => model.Customer);
        var changes = Record(editContext);
        Task Type(string text) => cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Input(text));

        await Type("Grace");
        await Type("Grace H");

        Assert.Equal([customer, customer], await Settled(() => changes.ToList()));
        Assert.True(await Settled(() => editContext.IsModified(customer)));
        Assert.Contains("modified", await Settled(() => editContext.FieldCssClass(customer)));
        Assert.False(editContext.IsModified(FieldIdentifier.Create(() => model.Address.City)));

        // Reporting the change does not read the model back into the form: the model is written on submit.
        Assert.Equal("Grace H", cut.Instance.EffectiveController!.Raw("Customer"));
        Assert.Equal("Ada", model.Customer);

        // The same value again is no change.
        await Type("Grace H");
        Assert.Equal(2, await Settled(() => changes.Count));
    }

    [Fact]
    public async Task Cells_and_rows_of_a_list_are_reported_by_their_members()
    {
        var model = PurchaseForm.Sample();
        var cut = RenderPurchase(model);
        var editContext = cut.Instance.EffectiveEditContext!;
        var form = cut.Instance.EffectiveController!;

        await cut.InvokeAsync(() => form.Engine.SetArrayItemValue("Lines", 1, "Sku", "C3"));
        Assert.True(await Settled(() => editContext.IsModified(FieldIdentifier.Create(() => model.Lines[1].Sku))));
        Assert.False(editContext.IsModified(FieldIdentifier.Create(() => model.Lines[0].Sku)));

        await cut.InvokeAsync(() => form.Engine.RemoveArrayItem("Lines", 0));
        Assert.True(await Settled(() => editContext.IsModified(FieldIdentifier.Create(() => model.Lines))));
    }

    [Fact]
    public async Task A_change_an_input_of_the_model_reports_is_reported_once()
    {
        var model = PurchaseForm.Sample();
        var cut = RenderPurchase(model, builder =>
        {
            builder.OpenComponent<InputText>(0);
            builder.AddComponentParameter(1, "id", "external");
            builder.AddComponentParameter(2, nameof(InputText.Value), model.Customer);
            builder.AddComponentParameter(3, nameof(InputText.ValueChanged), EventCallback.Factory.Create<string?>(this, v => model.Customer = v ?? ""));
            builder.AddComponentParameter(4, nameof(InputText.ValueExpression), (Expression<Func<string?>>)(() => model.Customer));
            builder.CloseComponent();
        });
        var changes = Record(cut.Instance.EffectiveEditContext!);

        await cut.InvokeAsync(() => cut.Find("#external").Change("Grace"));

        Assert.Equal("Grace", cut.Instance.EffectiveController!.Raw("Customer"));
        Assert.Equal([FieldIdentifier.Create(() => model.Customer)], await Settled(() => changes.ToList()));
    }

    [Fact]
    public async Task A_change_written_into_the_form_and_then_reported_by_its_input_is_reported_once()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "dyn",
            Fields = [new DynamicFieldSchema { Key = "email", Kind = FormFieldKind.Text }],
        });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(x => x.Form, form).Add(x => x.CascadeEditContext, true));
        var editContext = cut.Instance.EffectiveEditContext!;
        var changes = Record(editContext);
        var email = new FieldIdentifier(form, "email");

        // What an input bound to the controller does: write the value, then report it.
        await cut.InvokeAsync(() =>
        {
            form.SetValue("email", "ada@example.com");
            editContext.NotifyFieldChanged(email);
        });

        Assert.Equal([email], await Settled(() => changes.ToList()));
        Assert.True(editContext.IsModified(email));
    }

    [Fact]
    public async Task A_reset_of_the_form_or_of_a_field_is_unmodified()
    {
        var model = PurchaseForm.Sample();
        var cut = RenderPurchase(model);
        var editContext = cut.Instance.EffectiveEditContext!;
        var form = cut.Instance.EffectiveController!;
        var customer = FieldIdentifier.Create(() => model.Customer);
        var city = FieldIdentifier.Create(() => model.Address.City);

        await cut.InvokeAsync(() =>
        {
            form.Engine.SetValue("Customer", "Grace");
            form.Engine.SetValue("Address.City", "Lyon");
        });
        Assert.True(await Settled(editContext.IsModified));

        await cut.InvokeAsync(() => form.Engine.ResetField("Customer"));
        Assert.False(await Settled(() => editContext.IsModified(customer)));
        Assert.True(editContext.IsModified(city));

        await cut.InvokeAsync(form.Reset);
        Assert.False(await Settled(editContext.IsModified));

        // A change and a reset in one go: the reset wins.
        await cut.InvokeAsync(() =>
        {
            form.Engine.SetValue("Customer", "Grace");
            form.Reset();
        });
        Assert.False(await Settled(editContext.IsModified));
    }

    [Fact]
    public async Task MarkAsUnmodified_of_the_edit_context_holds_until_the_next_change()
    {
        var model = PurchaseForm.Sample();
        var cut = RenderPurchase(model);
        var editContext = cut.Instance.EffectiveEditContext!;
        var form = cut.Instance.EffectiveController!;

        await cut.InvokeAsync(() => form.Engine.SetValue("Customer", "Grace"));
        Assert.True(await Settled(editContext.IsModified));

        await cut.InvokeAsync(editContext.MarkAsUnmodified);
        Assert.False(await Settled(editContext.IsModified));

        await cut.InvokeAsync(() => form.Engine.SetValue("Address.City", "Lyon"));
        Assert.True(await Settled(() => editContext.IsModified(FieldIdentifier.Create(() => model.Address.City))));
        Assert.False(editContext.IsModified(FieldIdentifier.Create(() => model.Customer)));
    }

    [Fact]
    public void Attach_reports_changes_at_once()
    {
        var model = PurchaseForm.Sample();
        using var controller = new FormController<Purchase>(PurchaseForm.Create(), model);
        var editContext = new EditContext(model);
        using var tie = FormEditContext.Attach(editContext, controller);

        controller.Engine.SetValue("Customer", "Grace");

        Assert.True(editContext.IsModified(FieldIdentifier.Create(() => model.Customer)));
        Assert.Equal("Grace", controller.Raw("Customer"));
    }
}
