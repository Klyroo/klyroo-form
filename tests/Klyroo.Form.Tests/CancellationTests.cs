using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// The token of SubmitAsync, NextStepAsync and PreviousStepAsync: where it goes, and the state of the form after it is cancelled.
public sealed class CancellationTests
{
    private static CancellationToken None => TestContext.Current.CancellationToken;

    private sealed class Gate
    {
        public TaskCompletionSource<string?> Answer { get; private set; } = new();

        public CancellationToken Seen { get; private set; }

        public void Open() => Answer = new TaskCompletionSource<string?>();

        public async Task<string?> AskAsync(CancellationToken token)
        {
            Seen = token;
            return await Answer.Task.WaitAsync(token);
        }
    }

    [Fact]
    public async Task Cancelling_a_submission_during_an_async_rule_leaves_the_form_usable()
    {
        var gate = new Gate();
        var name = default(FormField<Signup, string>)!;
        var form = new FormController<Signup>(
            FormSchema.For<Signup>(s => name = s.Field(m => m.Name, f => f.RuleAsync(async (_, _, ct) => await gate.AskAsync(ct), TimeSpan.Zero))),
            new Signup { Name = "Ada" });
        using var cts = new CancellationTokenSource();

        var submit = form.SubmitAsync(cts.Token);
        Assert.True(form.IsSubmitting);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => submit);
        Assert.True(gate.Seen.IsCancellationRequested);
        Assert.False(form.IsSubmitting);
        Assert.False(form.IsValidating(name));
        Assert.False(form.SubmitFailed);
        Assert.Equal(0, form.SubmitFailureCount);
        Assert.Empty(form.GetErrorEntries());

        gate.Open();
        gate.Answer.SetResult(null);
        Assert.True(await form.SubmitAsync(None));
    }

    [Fact]
    public async Task A_token_cancelled_before_the_call_changes_nothing()
    {
        var form = new FormController<Signup>(FormSchema.For<Signup>(s => s.Field(m => m.Name, f => f.Required())), new Signup());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => form.SubmitAsync(cts.Token));

        Assert.False(form.IsSubmitting);
        Assert.False(form.SubmitFailed);
        Assert.Empty(form.GetErrorEntries());
    }

    [Fact]
    public async Task Cancelling_the_save_puts_the_previous_values_back_into_the_model()
    {
        var model = new Signup { Name = "Ada" };
        var name = default(FormField<Signup, string>)!;
        var form = new FormController<Signup>(FormSchema.For<Signup>(s => name = s.Field(m => m.Name)), model);
        form.Set(name, "Grace");
        using var cts = new CancellationTokenSource();
        var written = "";

        var submit = form.SubmitAsync(async (m, ct) =>
        {
            written = m.Name;
            await Task.Delay(Timeout.Infinite, ct);
            return true;
        }, model, cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => submit);
        Assert.Equal("Grace", written);
        Assert.Equal("Ada", model.Name);
        Assert.Equal("Grace", form.Get(name));
        Assert.True(form.IsDirty);
        Assert.False(form.IsSubmitting);
        Assert.False(form.SubmitFailed);

        Assert.True(await form.SubmitAsync((_, _) => Task.FromResult(true), model, None));
        Assert.Equal("Grace", model.Name);
    }

    [Fact]
    public async Task The_hooks_of_a_submission_receive_its_token()
    {
        using var cts = new CancellationTokenSource();
        var seen = new List<CancellationToken>();
        var form = new FormController<Signup>(FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.OnBeforeSubmit((_, _, ct) => { seen.Add(ct); return Task.FromResult(true); });
            s.OnSubmit((_, _, ct) => { seen.Add(ct); return Task.CompletedTask; });
        }), new Signup { Name = "Ada" });

        Assert.True(await form.SubmitAsync(cts.Token));

        Assert.Equal([cts.Token, cts.Token], seen);
    }

    [Fact]
    public async Task A_submission_cancelled_in_OnBeforeSubmit_does_not_reach_OnSubmit()
    {
        using var cts = new CancellationTokenSource();
        var submitted = false;
        var form = new FormController<Signup>(FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.OnBeforeSubmit(async (_, _) => { await cts.CancelAsync(); return true; });
            s.OnSubmit((_, _) => { submitted = true; return Task.CompletedTask; });
        }), new Signup { Name = "Ada" });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => form.SubmitAsync(cts.Token));

        Assert.False(submitted);
        Assert.False(form.IsSubmitting);
    }

    [Fact]
    public async Task A_step_change_that_is_cancelled_stays_on_the_step_and_can_be_tried_again()
    {
        var gate = new Gate();
        var form = new FormController<Signup>(FormSchema.For<Signup>(s =>
        {
            s.Step("a", "A", step => step.Field(m => m.Name, f => f.RuleAsync(async (_, _, ct) => await gate.AskAsync(ct), TimeSpan.Zero)));
            s.Step("b", "B", step => step.Field(m => m.Email));
        }), new Signup { Name = "Ada" });
        using var cts = new CancellationTokenSource();

        var next = form.NextStepAsync(cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        Assert.Equal(0, form.CurrentStepIndex);

        gate.Open();
        gate.Answer.SetResult(null);
        Assert.True(await form.NextStepAsync(None));
        Assert.Equal(1, form.CurrentStepIndex);
    }

    [Fact]
    public async Task The_step_hooks_receive_the_token_and_the_form_moves_again_after_a_cancelled_one()
    {
        using var cts = new CancellationTokenSource();
        var form = new FormController<Signup>(FormSchema.For<Signup>(s =>
        {
            s.Step("a", "A", step => step.Field(m => m.Name));
            s.Step("b", "B", step => step.Field(m => m.Email));
            s.OnBeforeNext(async (_, _, ct) => { await Task.Delay(ct.CanBeCanceled && ct == cts.Token ? Timeout.Infinite : 0, ct); return true; });
            s.OnBeforePrevious(async (_, _, ct) => { await Task.Delay(ct == cts.Token ? Timeout.Infinite : 0, ct); return true; });
        }), new Signup { Name = "Ada" });

        var next = form.NextStepAsync(cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        Assert.Equal(0, form.CurrentStepIndex);
        Assert.True(await form.NextStepAsync(None));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => form.PreviousStepAsync(cts.Token));
        Assert.Equal(1, form.CurrentStepIndex);
        Assert.True(await form.PreviousStepAsync(None));
    }

    [Fact]
    public async Task A_dynamic_form_is_cancelled_the_same_way_also_through_the_common_interface()
    {
        var gate = new Gate();
        var form = new DynamicFormController(new DynamicFormSchema
        {
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "name",
                    AsyncValidators = [new DynamicAsyncValidatorRule("free", async (_, _, ct) => await gate.AskAsync(ct)) { Debounce = TimeSpan.Zero }],
                },
            ],
        }, new Dictionary<string, object?> { ["name"] = "Ada" });
        IFormRuntime runtime = form;
        using var cts = new CancellationTokenSource();

        var submit = runtime.SubmitAsync(cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => submit);
        Assert.False(runtime.IsSubmitting);
        Assert.False(form.SubmitFailed);
        gate.Open();
        gate.Answer.SetResult(null);
        Assert.True(await runtime.SubmitAsync(None));
    }
}
