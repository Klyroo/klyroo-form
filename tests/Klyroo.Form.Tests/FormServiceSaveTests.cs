using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The save step of the overlay services, and what happens to an open form when the scope ends.
public sealed class FormServiceSaveTests : BunitContext
{
    public FormServiceSaveTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static readonly SignupForm Form = new();

    private FormService Typed => Services.GetRequiredService<FormService>();

    private DynamicFormService Runtime => Services.GetRequiredService<DynamicFormService>();

    private static DynamicFormSchema NameOnly => new() { Title = "Runtime", Fields = [new DynamicFieldSchema { Key = "name" }] };

    [Fact]
    public async Task A_refused_save_keeps_the_typed_form_open_with_its_reason_and_an_accepted_one_closes_it()
    {
        var provider = Render<KlyFormProvider>();
        var taken = true;
        var model = new Signup { Name = "Ada" };
        var task = Typed.CreateFormAsync(Form.Schema, model, onSave: (m, form, ct) =>
        {
            Assert.True(form.IsSubmitting);
            Assert.True(ct.CanBeCanceled);
            Assert.Equal("Grace", m.Name);
            if (taken) form.SetError(Form.Name, "This name is taken.");
            return Task.FromResult(!taken);
        });
        provider.Render();
        provider.Find("[data-form-field=Name] input").Input("Grace");

        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.True(Typed.IsOpen);
        Assert.False(task.IsCompleted);
        Assert.Contains("This name is taken.", provider.Find("[data-form-field=Name]").TextContent);
        Assert.Equal("Grace", provider.Find("[data-form-field=Name] input").GetAttribute("value"));
        Assert.Equal("Ada", model.Name);

        taken = false;
        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.False(Typed.IsOpen);
        var outcome = await task;
        Assert.True(outcome.IsCompleted);
        Assert.Equal("Grace", outcome.Model!.Name);
    }

    [Fact]
    public async Task A_save_that_throws_keeps_the_typed_form_open()
    {
        var provider = Render<KlyFormProvider>();
        var task = Typed.CreateFormAsync(Form.Schema, new Signup { Name = "Ada" }, onSave: (_, _, _) => throw new InvalidOperationException("boom"));
        provider.Render();

        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.True(Typed.IsOpen);
        Assert.False(task.IsCompleted);
        Assert.Contains("Something went wrong. Try again.", provider.Markup);
        Assert.DoesNotContain("boom", provider.Markup);
    }

    [Fact]
    public async Task SubmitActiveFormAsync_runs_the_save_step_with_the_token()
    {
        var provider = Render<KlyFormProvider>();
        using var cts = new CancellationTokenSource();
        CancellationToken typed = default, runtime = default;
        var first = Typed.CreateFormAsync(Form.Schema, new Signup { Name = "Ada" }, onSave: (_, _, ct) => { typed = ct; return Task.FromResult(true); });
        var second = Runtime.CreateFormAsync(NameOnly, onSave: (_, ct) => { runtime = ct; return Task.FromResult(false); });
        provider.Render();

        Assert.True(await provider.InvokeAsync(() => Typed.SubmitActiveFormAsync(cts.Token)));
        Assert.False(await provider.InvokeAsync(() => Runtime.SubmitActiveFormAsync(cts.Token)));

        Assert.Equal(cts.Token, typed);
        Assert.Equal(cts.Token, runtime);
        Assert.True((await first).IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.True(Runtime.IsOpen);
    }

    [Fact]
    public async Task A_refused_save_keeps_the_dynamic_form_open_and_an_accepted_one_closes_it()
    {
        var provider = Render<KlyFormProvider>();
        var accept = false;
        var task = Runtime.CreateFormAsync(NameOnly, onSave: (form, _) =>
        {
            if (!accept) form.SetFormError("The server refused it");
            return Task.FromResult(accept);
        });
        provider.Render();
        provider.Find("[data-form-field=name] input").Input("Ada");

        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.True(Runtime.IsOpen);
        Assert.False(task.IsCompleted);
        Assert.Contains("The server refused it", provider.Markup);

        accept = true;
        Runtime.ActiveForm!.ClearErrors(DynamicFormController.FormErrorKey);
        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.False(Runtime.IsOpen);
        var outcome = await task;
        Assert.True(outcome.IsCompleted);
        Assert.Equal("Ada", outcome.FormData["name"]);
    }

    [Fact]
    public async Task The_save_step_of_a_form_does_not_stay_for_the_next_one()
    {
        var provider = Render<KlyFormProvider>();
        _ = Runtime.CreateFormAsync(NameOnly, onSave: (_, _) => Task.FromResult(false));
        var second = Runtime.CreateFormAsync(NameOnly);
        provider.Render();

        Assert.True(await provider.InvokeAsync(() => Runtime.SubmitActiveFormAsync(TestContext.Current.CancellationToken)));
        Assert.True((await second).IsCompleted);
    }

    [Fact]
    public async Task Ending_the_scope_completes_the_tasks_of_the_open_forms()
    {
        var scope = Services.CreateScope();
        var typed = scope.ServiceProvider.GetRequiredService<FormService>();
        var runtime = scope.ServiceProvider.GetRequiredService<DynamicFormService>();
        var first = typed.CreateFormAsync(Form.Schema);
        var second = runtime.CreateFormAsync(NameOnly);

        scope.Dispose();

        Assert.True(first.IsCompleted);
        Assert.True(second.IsCompleted);
        Assert.False((await first).IsCompleted);
        Assert.False((await second).IsCompleted);
        Assert.False(typed.IsOpen);
        Assert.False(runtime.IsOpen);
        typed.Dispose();
        runtime.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => typed.CreateFormAsync(Form.Schema));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => runtime.CreateFormAsync(NameOnly));
    }
}
