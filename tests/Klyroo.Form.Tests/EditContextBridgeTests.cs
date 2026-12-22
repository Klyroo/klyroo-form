using System.Linq.Expressions;
using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// A form tied to a Blazor EditContext: its errors reach ValidationMessage and ValidationSummary, and an input that reports a change to the edit context
// writes into the form.
public sealed class EditContextBridgeTests : BunitContext
{
    public EditContextBridgeTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static RenderFragment Message<T>(Expression<Func<T>> member, string id) => builder =>
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", id);
        builder.OpenComponent<ValidationMessage<T>>(2);
        builder.AddComponentParameter(3, nameof(ValidationMessage<T>.For), member);
        builder.CloseComponent();
        builder.CloseElement();
    };

    private IRenderedComponent<KlyFormEngine<Purchase>> RenderPurchase(Purchase model, RenderFragment? content = null, FormSchema<Purchase>? schema = null) =>
        Render<KlyFormEngine<Purchase>>(p => p
            .Add(x => x.Schema, schema ?? PurchaseForm.Create())
            .Add(x => x.Model, model)
            .Add(x => x.CascadeEditContext, true)
            .Add(x => x.ChildContent, content));

    [Fact]
    public void Nothing_is_cascaded_unless_asked()
    {
        var cut = Render<KlyFormEngine<Purchase>>(p => p.Add(x => x.Schema, PurchaseForm.Create()).Add(x => x.Model, PurchaseForm.Sample()));

        Assert.Null(cut.Instance.EffectiveEditContext);
    }

    [Fact]
    public async Task Errors_reach_validation_messages_of_nested_members_and_list_cells()
    {
        var model = PurchaseForm.Sample();
        model.Address.City = "";
        model.Lines[1].Sku = "";
        var cut = RenderPurchase(model, builder =>
        {
            Message(() => model.Address.City, "city")(builder);
            Message(() => model.Lines[1].Sku, "sku")(builder);
            builder.OpenComponent<ValidationSummary>(10);
            builder.CloseComponent();
        });
        var editContext = cut.Instance.EffectiveEditContext!;

        Assert.Same(model, editContext.Model);
        Assert.False(await cut.InvokeAsync(() => editContext.ValidateAsync(Xunit.TestContext.Current.CancellationToken)));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.Find("#city").TextContent.Trim());
            Assert.NotEmpty(cut.Find("#sku").TextContent.Trim());
            Assert.Equal(2, cut.FindAll(".validation-errors li").Count);
        });
        var bridge = FormEditContext.Find(editContext)!;
        Assert.Equal(FieldIdentifier.Create(() => model.Lines[1].Sku), bridge.FieldIdentifierFor("Lines[1].Sku"));
        Assert.True(bridge.TryGetPath(FieldIdentifier.Create(() => model.Address.City), out var path));
        Assert.Equal("Address.City", path);
    }

    [Fact]
    public void An_input_bound_to_the_model_writes_into_the_form()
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

        cut.Find("#external").Change("Grace");

        var form = cut.Instance.EffectiveController!;
        Assert.Equal("Grace", form.Raw("Customer"));
        cut.WaitForAssertion(() => Assert.Equal("Grace", cut.Find("[data-form-field=Customer] input").GetAttribute("value")));

        // Emptied, the field is touched and shows its error in the form and to the edit context.
        cut.Find("#external").Change("");
        Assert.NotNull(form.ErrorOf("Customer"));
        Assert.Single(cut.Instance.EffectiveEditContext!.GetValidationMessages(FieldIdentifier.Create(() => model.Customer)));
    }

    [Fact]
    public async Task An_edit_context_you_give_is_tied_and_cascaded()
    {
        var model = PurchaseForm.Sample();
        var editContext = new EditContext(model);
        EditContext? seen = null;
        var cut = Render<KlyFormEngine<Purchase>>(p => p
            .Add(x => x.Schema, PurchaseForm.Create())
            .Add(x => x.Model, model)
            .Add(x => x.EditContext, editContext)
            .Add(x => x.ChildContent, (RenderFragment)(builder =>
            {
                builder.OpenComponent<Probe>(0);
                builder.AddComponentParameter(1, nameof(Probe.Seen), (Action<EditContext?>)(e => seen = e));
                builder.CloseComponent();
            })));

        Assert.Same(editContext, cut.Instance.EffectiveEditContext);
        Assert.Same(editContext, seen);
        Assert.NotNull(FormEditContext.Find(editContext));

        cut.Instance.EffectiveController!.SetFormError("Server says no");
        Assert.Contains("Server says no", editContext.GetValidationMessages());

        // The component goes, the tie and its messages go with it.
        await DisposeComponentsAsync();
        Assert.Null(FormEditContext.Find(editContext));
        Assert.Empty(editContext.GetValidationMessages());
    }

    private sealed class Probe : ComponentBase
    {
        [CascadingParameter] public EditContext? EditContext { get; set; }

        [Parameter] public Action<EditContext?>? Seen { get; set; }

        protected override void OnParametersSet() => Seen?.Invoke(EditContext);
    }

    [Fact]
    public void Typing_that_changes_no_message_tells_the_edit_context_nothing()
    {
        var model = PurchaseForm.Sample();
        model.Customer = "";
        var cut = RenderPurchase(model);
        var editContext = cut.Instance.EffectiveEditContext!;
        var changes = 0;
        editContext.OnValidationStateChanged += (_, _) => changes++;
        var input = () => cut.Find("[data-form-field=Customer] input");

        input().Input("A");
        input().Input("Ab");
        Assert.Equal(0, changes);

        input().Input("");
        input().Blur();
        Assert.Equal(1, changes);

        input().Input("G");
        input().Input("Gr");
        input().Input("Gra");
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task Validate_runs_the_rules_once_as_the_controller_does()
    {
        var calls = 0;
        var schema = FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.Rule(v => { calls++; return v.Length > 0; }, "Needed")));
        var model = new Purchase();
        var cut = RenderPurchase(model, schema: schema);

        cut.Instance.EffectiveController!.Validate();
        var byController = calls;
        calls = 0;
        await cut.InvokeAsync(() => cut.Instance.EffectiveEditContext!.ValidateAsync(Xunit.TestContext.Current.CancellationToken));

        Assert.Equal(byController, calls);
        Assert.Equal(["Needed"], cut.Instance.EffectiveEditContext!.GetValidationMessages());
    }

    [Fact]
    public async Task The_message_of_an_async_rule_arrives_when_the_rule_ends()
    {
        var gate = new TaskCompletionSource<string?>();
        var schema = FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.RuleAsync(async (_, _, ct) => await gate.Task.WaitAsync(ct), TimeSpan.Zero)));
        var model = new Purchase();
        var cut = RenderPurchase(model, Message(() => model.Customer, "customer"), schema);

        cut.Find("[data-form-field=Customer] input").Input("taken");
        cut.Find("[data-form-field=Customer] input").Blur();
        Assert.Empty(cut.Instance.EffectiveEditContext!.GetValidationMessages());

        await cut.InvokeAsync(() => gate.SetResult("Already taken"));

        cut.WaitForAssertion(() => Assert.Equal("Already taken", cut.Find("#customer").TextContent.Trim()));
    }

    [Fact]
    public void A_dynamic_form_names_its_fields_by_the_controller_and_the_key()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "dyn",
            Fields = [new DynamicFieldSchema { Key = "email", Kind = FormFieldKind.Text, Required = true }],
        });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(x => x.Form, form).Add(x => x.CascadeEditContext, true));
        var editContext = cut.Instance.EffectiveEditContext!;
        var id = new FieldIdentifier(form, "email");

        Assert.Same(form, editContext.Model);
        Assert.Equal(id, FormEditContext.Find(editContext)!.FieldIdentifierFor("email"));

        // An input bound to the controller wrote the value already; the notice marks the field touched, which shows its error.
        editContext.NotifyFieldChanged(id);
        Assert.Single(editContext.GetValidationMessages(id));
    }

    [Fact]
    public void Attach_ties_a_controller_rendered_another_way()
    {
        var model = PurchaseForm.Sample();
        using var controller = new FormController<Purchase>(PurchaseForm.Create(), model);
        var editContext = new EditContext(model);
        using var bridge = FormEditContext.Attach(editContext, controller);

        Assert.Throws<ArgumentException>(() => FormEditContext.Attach(editContext, controller));
        controller.Engine.SetError("Address.City", "Unknown city");
        Assert.Equal(["Unknown city"], editContext.GetValidationMessages(FieldIdentifier.Create(() => model.Address.City)));
    }
}
