using System.Linq.Expressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The asynchronous rules of a form tied to a Blazor EditContext: ValidateAsync of the edit context (so the submit of an EditForm) waits for them, and
// their messages reach the edit context when they end and only for the value they checked.
public sealed class EditContextAsyncRuleTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public EditContextAsyncRuleTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // A rule on Customer that waits for the test to answer for the value it was given.
    private sealed class Checks
    {
        private readonly Dictionary<string, TaskCompletionSource<string?>> _answers = [];

        public List<string> Asked { get; } = [];

        public FormSchema<Purchase> Schema(TimeSpan? debounce = null) =>
            FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.RuleAsync(async (value, _, ct) => await Ask(value).WaitAsync(ct), debounce ?? TimeSpan.Zero)));

        public Task<string?> Ask(string value)
        {
            lock (_answers)
            {
                Asked.Add(value);
                return Answer(value).Task;
            }
        }

        public TaskCompletionSource<string?> Answer(string value)
        {
            lock (_answers)
            {
                if (!_answers.TryGetValue(value, out var answer)) _answers[value] = answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return answer;
            }
        }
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

    private IRenderedComponent<KlyFormEngine<Purchase>> Render(Purchase model, FormSchema<Purchase> schema, RenderFragment? content = null) =>
        Render<KlyFormEngine<Purchase>>(p => p
            .Add(x => x.Schema, schema)
            .Add(x => x.Model, model)
            .Add(x => x.CascadeEditContext, true)
            .Add(x => x.ChildContent, content));

    [Fact]
    public async Task ValidateAsync_of_the_edit_context_waits_for_the_async_rules()
    {
        var checks = new Checks();
        var model = new Purchase { Customer = "taken" };
        var cut = Render(model, checks.Schema(), Message(() => model.Customer, "customer"));
        var editContext = cut.Instance.EffectiveEditContext!;

        var pass = cut.InvokeAsync(() => editContext.ValidateAsync(Ct));

        cut.WaitForAssertion(() => Assert.Equal(["taken"], checks.Asked));
        Assert.False(pass.IsCompleted);
        await cut.InvokeAsync(() => checks.Answer("taken").SetResult("Already taken"));

        Assert.False(await pass);
        Assert.Equal(["Already taken"], editContext.GetValidationMessages(FieldIdentifier.Create(() => model.Customer)));
        cut.WaitForAssertion(() => Assert.Equal("Already taken", cut.Find("#customer").TextContent.Trim()));
    }

    [Fact]
    public async Task ValidateAsync_of_the_edit_context_passes_once_the_async_rules_pass()
    {
        var checks = new Checks();
        var model = new Purchase { Customer = "free" };
        var cut = Render(model, checks.Schema());
        var editContext = cut.Instance.EffectiveEditContext!;

        var pass = cut.InvokeAsync(() => editContext.ValidateAsync(Ct));
        cut.WaitForAssertion(() => Assert.Single(checks.Asked));
        await cut.InvokeAsync(() => checks.Answer("free").SetResult(null));

        Assert.True(await pass);
        Assert.False(editContext.IsValidationFaulted());
    }

    [Fact]
    public async Task An_edit_form_submits_only_after_the_async_rules_answered()
    {
        var checks = new Checks();
        var model = new Purchase { Customer = "taken" };
        using var controller = new FormController<Purchase>(checks.Schema(), model);
        var editContext = new EditContext(model);
        var tie = FormEditContext.Attach(editContext, controller);
        var outcomes = new List<string>();
        var cut = Render<EditForm>(p => p
            .Add(x => x.EditContext, editContext)
            .Add(x => x.OnValidSubmit, EventCallback.Factory.Create<EditContext>(this, _ => outcomes.Add("valid")))
            .Add(x => x.OnInvalidSubmit, EventCallback.Factory.Create<EditContext>(this, _ => outcomes.Add("invalid")))
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => Message(() => model.Customer, "customer"))));

        var submit = cut.Find("form").SubmitAsync();
        cut.WaitForAssertion(() => Assert.Single(checks.Asked));
        Assert.Empty(outcomes);
        await cut.InvokeAsync(() => checks.Answer("taken").SetResult("Already taken"));
        await submit;

        Assert.Equal(["invalid"], outcomes);
        cut.WaitForAssertion(() => Assert.Equal("Already taken", cut.Find("#customer").TextContent.Trim()));
        // The messages it wrote go with the tie, on the dispatcher of the components that show them.
        await cut.InvokeAsync(tie.Dispose);
        Assert.Empty(editContext.GetValidationMessages());
    }

    [Fact]
    public async Task The_tie_validates_with_the_async_rules_on_any_framework()
    {
        var checks = new Checks();
        var model = new Purchase { Customer = "taken" };
        using var controller = new FormController<Purchase>(checks.Schema(), model);
        var editContext = new EditContext(model);
        using var tie = FormEditContext.Attach(editContext, controller);

        var validation = tie.ValidateAsync(Ct);
        Assert.False(validation.IsCompleted);
        checks.Answer("taken").SetResult("Already taken");

        Assert.False(await validation);
        Assert.Equal(["Already taken"], editContext.GetValidationMessages(FieldIdentifier.Create(() => model.Customer)));
    }

    [Fact]
    public async Task Validate_of_the_edit_context_starts_the_async_rules_it_cannot_wait_for()
    {
        var checks = new Checks();
        var model = new Purchase { Customer = "taken" };
        var cut = Render(model, checks.Schema(debounce: TimeSpan.FromMinutes(10)), Message(() => model.Customer, "customer"));
        var editContext = cut.Instance.EffectiveEditContext!;

        // The synchronous Validate (what an EditForm calls on .NET 10) uses the answers already known, and starts the rules that have none at once.
#pragma warning disable CS0618 // Obsolete on .NET 11 in favour of ValidateAsync.
        Assert.True(await cut.InvokeAsync(editContext.Validate));
#pragma warning restore CS0618
        cut.WaitForAssertion(() => Assert.Equal(["taken"], checks.Asked));

        await cut.InvokeAsync(() => checks.Answer("taken").SetResult("Already taken"));
        cut.WaitForAssertion(() => Assert.Equal("Already taken", cut.Find("#customer").TextContent.Trim()));

        // The answer is known now: a submit does not ask again.
        Assert.False(await cut.InvokeAsync(() => cut.Instance.EffectiveController!.SubmitAsync()));
        Assert.Single(checks.Asked);
    }

    [Fact]
    public async Task A_rule_that_throws_faults_the_validation_of_the_edit_context()
    {
        var schema = FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.RuleAsync(async (_, _, ct) =>
        {
            await Task.Yield();
            throw new HttpRequestException("The service is down");
        })));
        var model = new Purchase { Customer = "anyone" };
        var cut = Render(model, schema);
        var editContext = cut.Instance.EffectiveEditContext!;

        Assert.False(await cut.InvokeAsync(() => editContext.ValidateAsync(Ct)));
        Assert.True(editContext.IsValidationFaulted());
    }

    [Fact]
    public async Task A_value_that_keeps_changing_under_its_rule_is_never_reported_valid()
    {
        FormController<Purchase>? form = null;
        var schema = FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.RuleAsync(async (value, _, ct) =>
        {
            await Task.Yield();
            form!.Engine.SetValue("Customer", value + "!");
            return null;
        })));
        var model = new Purchase { Customer = "moving" };
        using var controller = new FormController<Purchase>(schema, model);
        form = controller;
        var editContext = new EditContext(model);
        using var tie = FormEditContext.Attach(editContext, controller);

        Assert.False(await editContext.ValidateAsync(Ct));
        Assert.True(editContext.IsValidationFaulted());
        Assert.Empty(editContext.GetValidationMessages());
    }

    [Fact]
    public async Task The_answer_for_a_replaced_value_never_reaches_the_edit_context()
    {
        var checks = new Checks();
        var model = new Purchase();
        var cut = Render(model, checks.Schema(), Message(() => model.Customer, "customer"));
        var editContext = cut.Instance.EffectiveEditContext!;
        var customer = FieldIdentifier.Create(() => model.Customer);
        Task Type(string text) => cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Input(text));

        await Type("first");
        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Blur());
        await Type("second");
        cut.WaitForAssertion(() => Assert.Equal(["first", "second"], checks.Asked));

        await cut.InvokeAsync(() => checks.Answer("first").SetResult("First is taken"));
        Assert.Empty(editContext.GetValidationMessages(customer));

        await cut.InvokeAsync(() => checks.Answer("second").SetResult("Second is taken"));
        cut.WaitForAssertion(() => Assert.Equal(["Second is taken"], editContext.GetValidationMessages(customer)));

        // A new value clears the answer for the old one.
        await Type("third");
        Assert.Empty(editContext.GetValidationMessages(customer));
        cut.WaitForAssertion(() => Assert.Empty(cut.Find("#customer").TextContent.Trim()));
    }

    [Fact]
    public async Task The_edit_context_shows_a_field_as_pending_while_its_rule_checks_it()
    {
        var checks = new Checks();
        var model = new Purchase();
        var cut = Render(model, checks.Schema());
        var editContext = cut.Instance.EffectiveEditContext!;
        var customer = FieldIdentifier.Create(() => model.Customer);
        Assert.False(editContext.IsValidationPending(customer));

        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Input("taken"));
        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Blur());

        Assert.True(editContext.IsValidationPending(customer));
        Assert.Contains("pending", editContext.FieldCssClass(customer));

        await cut.InvokeAsync(() => checks.Answer("taken").SetResult("Already taken"));
        await WaitUntil(() => !editContext.IsValidationPending(customer));
        Assert.Equal(["Already taken"], editContext.GetValidationMessages(customer));
        Assert.Contains("invalid", editContext.FieldCssClass(customer));
    }

    [Fact]
    public async Task A_rule_that_throws_in_the_background_shows_the_field_as_faulted_until_it_changes()
    {
        var calls = 0;
        var schema = FormSchema.For<Purchase>(s => s.Field(m => m.Customer, f => f.RuleAsync(async (_, _, _) =>
        {
            calls++;
            await Task.Yield();
            throw new HttpRequestException("The service is down");
        })));
        var model = new Purchase();
        var cut = Render(model, schema);
        var editContext = cut.Instance.EffectiveEditContext!;
        var customer = FieldIdentifier.Create(() => model.Customer);

        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Input("anyone"));
        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Blur());
        await WaitUntil(() => editContext.IsValidationFaulted(customer));
        Assert.Empty(editContext.GetValidationMessages(customer));

        // Emptied, the field has nothing to check: the fault of the last check goes.
        await cut.InvokeAsync(() => cut.Find("[data-form-field=Customer] input").Input(""));
        Assert.False(editContext.IsValidationFaulted(customer));
        Assert.False(editContext.IsValidationPending(customer));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Untying_ends_the_checks_the_edit_context_shows_and_writes_no_late_answer()
    {
        var checks = new Checks();
        var model = new Purchase();
        using var controller = new FormController<Purchase>(checks.Schema(), model);
        var editContext = new EditContext(model);
        var customer = FieldIdentifier.Create(() => model.Customer);
        var tie = FormEditContext.Attach(editContext, controller);

        controller.Engine.SetValue("Customer", "taken", markTouched: true);
        Assert.True(editContext.IsValidationPending(customer));

        tie.Dispose();
        await WaitUntil(() => !editContext.IsValidationPending(customer));

        // The check of the controller goes on, and its answer stays in the controller.
        Assert.True(controller.HasPendingValidation);
        checks.Answer("taken").SetResult("Already taken");
        await WaitUntil(() => !controller.HasPendingValidation);
        Assert.Equal("Already taken", controller.Engine.Errors["Customer"]);
        Assert.Empty(editContext.GetValidationMessages());
    }

    // Polls on the dispatcher: the state of the edit context settles without a render of the form.
    private async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !await Renderer.Dispatcher.InvokeAsync(condition); i++) await Task.Delay(10, Ct);
        Assert.True(await Renderer.Dispatcher.InvokeAsync(condition));
    }
}
