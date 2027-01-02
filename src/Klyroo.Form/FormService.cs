using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;

namespace Klyroo.Form;

/// <summary>Result of an overlay opened with <see cref="FormService.CreateFormAsync{TModel}(FormSchema{TModel}, FormOverlayOptions{TModel})"/>.</summary>
/// <typeparam name="TModel">The model of the form.</typeparam>
/// <param name="IsCompleted"><c>true</c> when the form was submitted successfully, <c>false</c> when it was closed without submitting.</param>
/// <param name="Model">When completed, the model that was submitted: the one you passed, with the values written into it, or the new one the form created. Otherwise the model you passed (unchanged), or <c>null</c> when you passed none.</param>
public sealed record FormSubmitOutcome<TModel>(bool IsCompleted, TModel? Model);

/// <summary>
/// Opens a typed form as an overlay and returns its result as a task. Register it with <c>AddKlyrooForm()</c> (scoped) and mount one <c>KlyFormProvider</c> in the layout so the form has somewhere to render.
/// The runtime counterpart, for a form known only at run time, is <see cref="Dynamic.DynamicFormService"/>.
/// </summary>
public sealed class FormService : IDisposable
{
    private bool _disposed;

    /// <summary>Raised when a form is opened, submitted or closed. <c>KlyFormProvider</c> subscribes to it to re-render.</summary>
    public event Action? Changed;

    internal FormOverlay? Active { get; private set; }

    // Set by AddKlyrooForm() in Development, to say when a form opens and no provider shows it.
    internal Action? Opened { get; set; }

    // A provider has been mounted in this scope, even if it is gone since.
    internal bool Served { get; set; }

    internal bool IsUnseen => IsOpen && !Served && Changed is null;

    /// <summary><c>true</c> while a form is open.</summary>
    public bool IsOpen => Active is not null;

    /// <summary>Opens a form in the mounted <c>KlyFormProvider</c> and waits for its result. Opening a form while another is open replaces it, and the replaced form's task completes with <see cref="FormSubmitOutcome{TModel}.IsCompleted"/> set to <c>false</c>, as if it had been closed.</summary>
    /// <typeparam name="TModel">The model of the form.</typeparam>
    /// <param name="schema">The form to show.</param>
    /// <param name="model">The model to edit: its values start the form, and a submit writes the values back into it. Without one a submit creates a new model.</param>
    /// <param name="mode">How to present the form.</param>
    /// <param name="onSave">Your save step, called with the model after validation and the hooks, while the form is still open and shows that it saves. Return <c>true</c> to close the form. Return <c>false</c> to keep it open with what the user typed: the model gets its previous values again. The controller it receives is where you say why, with <c>SetError</c> or <c>SetFormError</c>. An exception keeps the form open too, with a general message. The token is cancelled when the form goes away. Without a save step the form closes as soon as it is valid, and you save after the task ends.</param>
    /// <returns>A task that completes with <see cref="FormSubmitOutcome{TModel}.IsCompleted"/> set to <c>true</c> after a successful submit, or <c>false</c> after <see cref="CloseForm"/>, when another form replaces it or when the service is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="schema"/> is <c>null</c>.</exception>
    /// <exception cref="ObjectDisposedException">The service was disposed.</exception>
    public Task<FormSubmitOutcome<TModel>> CreateFormAsync<[DynamicallyAccessedMembers(FormModelTrim.Members)] TModel>(
        FormSchema<TModel> schema,
        TModel? model = default,
        FormShellMode mode = FormShellMode.Modal,
        Func<TModel, FormController<TModel>, CancellationToken, Task<bool>>? onSave = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return CreateFormAsync(schema, new FormOverlayOptions<TModel> { Model = model, Mode = mode, OnSave = onSave });
    }

    /// <summary>Opens a form in the mounted <c>KlyFormProvider</c> and waits for its result, with the text of its submit button and the other settings in one object. Opening a form while another is open replaces it, and the replaced form's task completes with <see cref="FormSubmitOutcome{TModel}.IsCompleted"/> set to <c>false</c>, as if it had been closed.</summary>
    /// <typeparam name="TModel">The model of the form.</typeparam>
    /// <param name="schema">The form to show.</param>
    /// <param name="options">What the form edits, how it looks and how it saves.</param>
    /// <returns>A task that completes with <see cref="FormSubmitOutcome{TModel}.IsCompleted"/> set to <c>true</c> after a successful submit, or <c>false</c> after <see cref="CloseForm"/>, when another form replaces it or when the service is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="schema"/> or <paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="ObjectDisposedException">The service was disposed.</exception>
    public Task<FormSubmitOutcome<TModel>> CreateFormAsync<[DynamicallyAccessedMembers(FormModelTrim.Members)] TModel>(FormSchema<TModel> schema, FormOverlayOptions<TModel> options)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var replaced = Active;
        var overlay = new FormOverlay<TModel>(this, schema, options);
        Active = overlay;
        Changed?.Invoke();
        Opened?.Invoke();
        replaced?.Abandon();
        return overlay.Outcome;
    }

    /// <summary>Submits the open form, with the save step given to <see cref="CreateFormAsync{TModel}(FormSchema{TModel}, FormOverlayOptions{TModel})"/>. On success it closes the form and completes the task of <see cref="CreateFormAsync{TModel}(FormSchema{TModel}, FormOverlayOptions{TModel})"/>.</summary>
    /// <param name="cancellationToken">Passed to the asynchronous rules, the hooks and the save step. When it is cancelled the call throws <see cref="OperationCanceledException"/> and the form stays open.</param>
    /// <returns><c>true</c> if the form was submitted; <c>false</c> if no form is open or submission failed.</returns>
    public Task<bool> SubmitActiveFormAsync(CancellationToken cancellationToken = default) => Active?.SubmitAsync(cancellationToken) ?? Task.FromResult(false);

    /// <summary>Closes the open form without submitting and completes the task of <see cref="CreateFormAsync{TModel}(FormSchema{TModel}, FormOverlayOptions{TModel})"/> with <see cref="FormSubmitOutcome{TModel}.IsCompleted"/> set to <c>false</c>. Does nothing when no form is open.</summary>
    public void CloseForm() => Active?.Close();

    /// <summary>Completes the task of the open form as if it had been closed, so that code awaiting it does not wait forever. Dependency injection calls it at the end of the scope (the end of the circuit in Blazor Server, of the app in .NET MAUI). No form can be opened after it.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Nobody is told: the provider goes away with the scope.
        var open = Active;
        Active = null;
        open?.Abandon();
    }

    internal void Release(FormOverlay overlay)
    {
        if (!ReferenceEquals(Active, overlay)) return;
        Active = null;
        Changed?.Invoke();
    }
}

// The form an overlay shows, whatever its model: what the provider needs to render it and to follow its state.
internal abstract class FormOverlay
{
    public abstract FormEngine Engine { get; }

    public abstract string? Title { get; }

    public abstract FormShellMode Mode { get; }

    public abstract RenderFragment Body();

    public abstract Task<bool> SubmitAsync(CancellationToken cancellationToken);

    public abstract void Close();

    // Another form took its place: it ends as if it had been closed, and the service has already moved on.
    public abstract void Abandon();
}

internal sealed class FormOverlay<[DynamicallyAccessedMembers(FormModelTrim.Members)] TModel> : FormOverlay
{
    private readonly FormService _service;
    private readonly FormController<TModel> _controller;
    private readonly TModel? _model;
    private readonly string? _submitLabel;
    private readonly Func<TModel, CancellationToken, Task<bool>>? _save;
    private readonly TaskCompletionSource<FormSubmitOutcome<TModel>> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FormOverlay(FormService service, FormSchema<TModel> schema, FormOverlayOptions<TModel> options)
    {
        _service = service;
        _model = options.Model;
        _submitLabel = options.SubmitLabel;
        Mode = options.Mode;
        _controller = new FormController<TModel>(schema, options.Model);
        if (options.OnSave is { } onSave) _save = (value, ct) => onSave(value, _controller, ct);
    }

    public Task<FormSubmitOutcome<TModel>> Outcome => _result.Task;

    public override FormEngine Engine => _controller.Engine;

    public override string? Title => _controller.Title;

    public override FormShellMode Mode { get; }

    public override RenderFragment Body() => builder =>
    {
        // The same wrapper as the runtime overlay: a fullscreen form does not stretch over the whole viewport.
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", Mode == FormShellMode.Fullscreen ? "mx-auto w-full max-w-3xl" : "w-full");
        builder.OpenComponent<KlyFormEngine<TModel>>(2);
        builder.SetKey(this);
        builder.AddComponentParameter(3, nameof(KlyFormEngine<TModel>.Form), _controller);
        builder.AddComponentParameter(4, nameof(KlyFormEngine<TModel>.Model), _model);
        builder.AddComponentParameter(5, nameof(KlyFormEngine<TModel>.Shell), Mode);
        builder.AddComponentParameter(6, nameof(KlyFormEngine<TModel>.OnSubmit), EventCallback.Factory.Create<TModel>(this, Complete));
        builder.AddComponentParameter(7, nameof(KlyFormEngine<TModel>.OnCancel), EventCallback.Factory.Create(this, Close));
        builder.AddComponentParameter(8, nameof(KlyFormEngine<TModel>.OnSave), _save);
        builder.AddComponentParameter(9, nameof(KlyFormEngine<TModel>.SubmitLabel), _submitLabel);
        builder.CloseComponent();
        builder.CloseElement();
    };

    public override async Task<bool> SubmitAsync(CancellationToken cancellationToken)
    {
        TModel? submitted = default;
        var ok = await _controller.SubmitAsync(async (value, ct) =>
        {
            submitted = value;
            return _save is null || await _save(value, ct);
        }, _model, cancellationToken);
        if (ok) Complete(submitted!);
        return ok;
    }

    public void Complete(TModel model)
    {
        _service.Release(this);
        _result.TrySetResult(new FormSubmitOutcome<TModel>(true, model));
        _controller.Dispose();
    }

    public override void Close()
    {
        _service.Release(this);
        _result.TrySetResult(new FormSubmitOutcome<TModel>(false, _model));
        _controller.Dispose();
    }

    public override void Abandon()
    {
        _result.TrySetResult(new FormSubmitOutcome<TModel>(false, _model));
        _controller.Dispose();
    }
}
