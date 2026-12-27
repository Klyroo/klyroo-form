using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components.Forms;

namespace Klyroo.Form;

/// <summary>
/// Ties a Klyroo form to a Blazor <see cref="Microsoft.AspNetCore.Components.Forms.EditContext"/>, so that the validation components and inputs of Blazor and of
/// other libraries work inside it. The errors the form shows are written to a <see cref="ValidationMessageStore"/> of the edit context, so
/// <c>ValidationMessage</c> and <c>ValidationSummary</c> show them. A field an input reports with <see cref="EditContext.NotifyFieldChanged"/> is read back
/// into the form: the new value of the member of the model when the field is bound to one, and the field is marked touched, which validates it as the user
/// leaving it would. A value the form changes itself is reported with <see cref="EditContext.NotifyFieldChanged"/>, so
/// <see cref="EditContext.IsModified()"/> and the <c>modified</c> class follow the form, and a reset of the form marks its fields unmodified.
/// <c>ValidateAsync</c> of the edit context (on .NET 11, so the submit of an <c>EditForm</c>) validates the whole form as a submit does,
/// waiting for its asynchronous rules; on .NET 10, where the edit context validates synchronously, <see cref="ValidateAsync(CancellationToken)"/> does.
/// On .NET 11 the edit context also shows the asynchronous check of a field as pending while it runs, and as faulted when a rule threw. The components
/// create one when you set their <c>EditContext</c> or <c>CascadeEditContext</c> parameter; create one yourself with
/// <see cref="Attach(EditContext, IFormRuntime)"/> for a controller you render another way.
/// </summary>
/// <remarks>
/// A field is named as <see cref="FieldIdentifier.Create{TField}"/> names the member it is bound to: <c>() =&gt; model.Address.City</c> is the member
/// <c>City</c> of <c>model.Address</c>, and <c>() =&gt; model.Lines[0].Sku</c> the member <c>Sku</c> of the first item, when the
/// <see cref="Microsoft.AspNetCore.Components.Forms.EditContext.Model"/> is the model the form edits. A field with no member there (a dynamic form, a row added
/// in the form, another model) is named by the edit context model and the path of the field (<c>lines[2].sku</c>): see <see cref="FieldIdentifierFor(string)"/>.
/// Do not add a <c>DataAnnotationsValidator</c> as well: the rules of the form already run, and the attributes would be checked twice.
/// </remarks>
public sealed class FormEditContext : IDisposable
{
    private static readonly object PropertyKey = new();

    private readonly FormEngine _engine;
    private readonly ValidationMessageStore _store;
    private readonly Func<Action, Task>? _dispatch;
    private Dictionary<FieldIdentifier, string[]> _shown = [];
    private Dictionary<FieldIdentifier, string>? _paths;
    private bool _disposed;

    // The paths whose change the form made and the edit context is told of once the work in progress on the dispatcher ends, unless an input reports it
    // first; whether that report is planned; the path an input reported that is being written into the form; whether the tie is reporting a change.
    private readonly List<string> _unannounced = [];
    private bool _flushScheduled;
    private string? _applying;
    private bool _announcing;

    // The fields the tie reported as changed, so a reset of the form marks them unmodified even when their row is gone.
    private readonly HashSet<FieldIdentifier> _announced = [];
#if NET11_0_OR_GREATER
    // Ends the checks the edit context tracks for the form when the tie goes, so none stays pending.
    private readonly TaskCompletionSource _untied = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The fields whose last check the edit context shows as faulted.
    private readonly HashSet<string> _faulted = new(StringComparer.Ordinal);
#endif

    private FormEditContext(EditContext editContext, IFormRuntime form, Func<Action, Task>? dispatch)
    {
        EditContext = editContext;
        Form = form;
        _engine = FormRuntime.EngineOf(form);
        _dispatch = dispatch;
        _store = new ValidationMessageStore(editContext);
        editContext.Properties[PropertyKey] = this;
        editContext.OnFieldChanged += OnFieldChanged;
        editContext.OnValidationRequested += OnValidationRequested;
        form.Changed += OnFormChanged;
        _engine.ValueChanged += OnValueChanged;
        _engine.ValuesReset += OnValuesReset;
#if NET11_0_OR_GREATER
        _engine.AsyncCheckChanged += OnAsyncCheckChanged;
#endif
        Sync();
    }

    /// <summary>The edit context the form is tied to.</summary>
    public EditContext EditContext { get; }

    /// <summary>The controller of the form: a <see cref="FormController{TModel}"/> or a <see cref="Dynamic.DynamicFormController"/>.</summary>
    public IFormRuntime Form { get; }

    /// <summary>Ties a form to an edit context. Dispose the result to untie them; the messages it wrote are removed.</summary>
    /// <param name="editContext">The edit context, whose <see cref="EditContext.Model"/> is the model the form edits for its fields to be named by their members.</param>
    /// <param name="form">The controller of the form.</param>
    /// <returns>The tie between the two.</returns>
    /// <exception cref="ArgumentException"><paramref name="form"/> is a runtime that Klyroo.Form did not create, or the edit context is already tied to a form.</exception>
    public static FormEditContext Attach(EditContext editContext, IFormRuntime form) => Attach(editContext, form, null);

    internal static FormEditContext Attach(EditContext editContext, IFormRuntime form, Func<Action, Task>? dispatch)
    {
        ArgumentNullException.ThrowIfNull(editContext);
        ArgumentNullException.ThrowIfNull(form);
        if (Find(editContext) is not null) throw new ArgumentException("The edit context is already tied to a form: dispose that FormEditContext first.", nameof(editContext));
        return new FormEditContext(editContext, form, dispatch);
    }

    /// <summary>The tie of an edit context to a form, or <c>null</c> when it has none. A component inside a form reaches the form through its cascading edit context with it.</summary>
    /// <param name="editContext">The edit context.</param>
    /// <returns>The tie, or <c>null</c>.</returns>
    public static FormEditContext? Find(EditContext editContext)
    {
        ArgumentNullException.ThrowIfNull(editContext);
        return editContext.Properties.TryGetValue(PropertyKey, out var value) ? value as FormEditContext : null;
    }

    /// <summary>The <see cref="FieldIdentifier"/> of a field or a cell of a list: the object that holds its member in the model of the edit context and the name of the member, else the model of the edit context and the path.</summary>
    /// <param name="path">The key of a field (<c>Address.City</c>) or the path of a cell (<c>lines[0].sku</c>, see <c>FormController.CellPath</c>).</param>
    /// <returns>The identifier <c>ValidationMessage</c> and the inputs use for it.</returns>
    public FieldIdentifier FieldIdentifierFor(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _engine.TryGetMemberOwner(EditContext.Model, path, out var holder, out var member)
            ? new FieldIdentifier(holder, member)
            : new FieldIdentifier(EditContext.Model, path);
    }

    /// <summary>The <see cref="FieldIdentifier"/> of a field of a typed form.</summary>
    /// <typeparam name="TModel">The model of the form.</typeparam>
    /// <param name="field">The field.</param>
    /// <returns>The identifier <c>ValidationMessage</c> and the inputs use for it.</returns>
    public FieldIdentifier FieldIdentifierFor<TModel>(FormItem<TModel> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return FieldIdentifierFor(field.Key);
    }

    /// <summary>The path of the field or cell an identifier names, when it names one of this form.</summary>
    /// <param name="field">The identifier.</param>
    /// <param name="path">The key of the field or the path of the cell.</param>
    /// <returns><c>true</c> when the identifier names a field or a cell of the form.</returns>
    public bool TryGetPath(in FieldIdentifier field, [NotNullWhen(true)] out string? path) => Paths().TryGetValue(field, out path);

    /// <summary>
    /// Validates the whole form as a submit does, waiting for its asynchronous rules, and writes its errors to the edit context. On .NET 11,
    /// <c>ValidateAsync</c> of the edit context does the same; call this on .NET 10, where the edit context only validates synchronously, before you save
    /// what an <c>EditForm</c> submitted.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait for the asynchronous rules.</param>
    /// <returns><c>true</c> when the form has no error. An exception an asynchronous rule throws reaches the caller.</returns>
    /// <exception cref="ObjectDisposedException">The tie was disposed.</exception>
    public async Task<bool> ValidateAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var valid = await _engine.ValidateAsync(currentStepOnly: false, cancellationToken);
        if (_dispatch is null) Sync();
        else await _dispatch(Sync);
        return valid;
    }

    /// <summary>Unties the form and the edit context, and removes the messages written to it.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Form.Changed -= OnFormChanged;
        _engine.ValueChanged -= OnValueChanged;
        _engine.ValuesReset -= OnValuesReset;
        _unannounced.Clear();
#if NET11_0_OR_GREATER
        _engine.AsyncCheckChanged -= OnAsyncCheckChanged;
        _untied.TrySetResult();
#endif
        EditContext.OnFieldChanged -= OnFieldChanged;
        EditContext.OnValidationRequested -= OnValidationRequested;
        EditContext.Properties.Remove(PropertyKey);
        if (_shown.Count > 0)
        {
            _store.Clear();
            _shown = [];
            EditContext.NotifyValidationStateChanged();
        }
    }

    private void OnFormChanged()
    {
        // Rows come and go: the names of the cells are found again when asked.
        _paths = null;
        if (_dispatch is null) Sync();
        else _ = _dispatch(Sync);
    }

    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
#if NET11_0_OR_GREATER
        // ValidateAsync of the edit context awaits the validation of the form with its asynchronous rules. The synchronous Validate refuses async work by
        // throwing (whether the request is async is not public): the form is then validated as on .NET 10, below.
        try
        {
            e.AddAsyncValidator(ValidatePassAsync);
            return;
        }
        catch (InvalidOperationException)
        {
        }
#endif
        _engine.Validate();
        // The request cannot wait for the asynchronous rules: they start now, and their messages arrive when they end.
        _engine.StartAsyncChecks();
        Sync();
    }

#if NET11_0_OR_GREATER
    // One validation pass of the edit context. ValidateAsync of the edit context is valid when it holds no message and no validator faulted, so a form the
    // engine refuses with no message to show (a value that changed under its rules every time they ran) faults the pass rather than letting it pass.
    private async Task ValidatePassAsync(CancellationToken cancellationToken)
    {
        var valid = await _engine.ValidateAsync(currentStepOnly: false, cancellationToken);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Sync();
        if (!valid && _shown.Count == 0)
        {
            throw new InvalidOperationException("The form is not valid but has no message to show: a value changed while its asynchronous rules checked it, each time they ran.");
        }
    }
#endif

#if NET11_0_OR_GREATER
    private void OnAsyncCheckChanged(string path, Task<Exception?>? outcome)
    {
        if (_dispatch is null) Track(path, outcome);
        else _ = _dispatch(() => Track(path, outcome));
    }

    // The check of a field is registered with the edit context, which shows it as pending (IsValidationPending, the "pending" class of an input) until it
    // ends and as faulted when a rule threw. A field left with no check drops a fault shown for the last one.
    private void Track(string path, Task<Exception?>? outcome)
    {
        if (_disposed) return;
        bool faulted;
        lock (_faulted) faulted = _faulted.Remove(path);
        if (outcome is null)
        {
            if (faulted) EditContext.RegisterAsyncFieldValidator(FieldIdentifierFor(path), _ => Task.CompletedTask);
            return;
        }
        EditContext.RegisterAsyncFieldValidator(FieldIdentifierFor(path), token => WaitForCheckAsync(path, outcome, token));
    }

    private async Task WaitForCheckAsync(string path, Task<Exception?> outcome, CancellationToken cancellationToken)
    {
        // The edit context cancels the token when it replaces the check (a newer one, a validation of the whole form): the run of the form goes on.
        var ended = await Task.WhenAny(outcome, _untied.Task).WaitAsync(cancellationToken);
        if (ended != outcome || await outcome is not { } fault || _disposed) return;
        lock (_faulted) _faulted.Add(path);
        throw new InvalidOperationException($"An asynchronous rule of '{path}' failed.", fault);
    }
#endif

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        // The tie reporting a change of the form: the model has not been written yet, so reading it back would undo the edit.
        if (_announcing) return;
        if (!TryGetPath(e.FieldIdentifier, out var path)) return;
        // An input reported the change itself: the tie does not report it a second time.
        _unannounced.Remove(path);
        var isCell = FormEngine.TryParseCellPath(path, out var list, out var row, out var column);
        _applying = path;
        try
        {
            // An input bound to the member of the model changed the model: its value goes into the form. An input bound to the form (or a field with no
            // member) already wrote its value: the field is only marked touched.
            if (_engine.TryReadModelControl(EditContext.Model, path, out var control) && !FormEngine.ValuesEqual(control, CurrentValue(path)))
            {
                if (isCell) _engine.SetArrayItemValue(list, row, column, control, markTouched: true);
                else _engine.SetValue(path, control, markTouched: true);
                return;
            }
            if (isCell) _engine.MarkArrayItemTouched(list, row, column);
            else _engine.MarkTouched(path);
        }
        finally
        {
            _applying = null;
        }
    }

    // A value the form changed (a control of the form, a row added or removed, a draft, your code) is reported to the edit context with NotifyFieldChanged,
    // as an input of Blazor reports its own, so IsModified, OnFieldChanged and the "modified" class follow the form. The report waits for the work in
    // progress on the dispatcher to end: an input bound to the form writes the value and then reports it itself, and the field is then reported once.
    private void OnValueChanged(string path)
    {
        // The value an input reported, written into the form by the tie.
        if (path == _applying) return;
        if (_dispatch is null) Announce(path);
        else _ = _dispatch(() => Defer(path));
    }

    private void Defer(string path)
    {
        if (_disposed) return;
        if (!_unannounced.Contains(path)) _unannounced.Add(path);
        if (_flushScheduled) return;
        _flushScheduled = true;
        if (SynchronizationContext.Current is { } context) context.Post(_ => Flush(), null);
        else Flush();
    }

    private void Flush()
    {
        _flushScheduled = false;
        var paths = _unannounced.ToArray();
        _unannounced.Clear();
        foreach (var path in paths) Announce(path);
    }

    private void Announce(string path)
    {
        if (_disposed) return;
        var field = FieldIdentifierFor(path);
        _announced.Add(field);
        _announcing = true;
        try
        {
            EditContext.NotifyFieldChanged(field);
        }
        finally
        {
            _announcing = false;
        }
    }

    // Values back at their baseline (a reset of the form or of a field, a new model) are unmodified for the edit context too.
    private void OnValuesReset(string? path)
    {
        if (_dispatch is null) Unmodify(path);
        else _ = _dispatch(() => Unmodify(path));
    }

    private void Unmodify(string? path)
    {
        if (_disposed) return;
        // Rows may have come or gone with the values.
        _paths = null;
        var paths = Paths();
        if (path is null)
        {
            _unannounced.Clear();
            foreach (var field in paths.Keys) EditContext.MarkAsUnmodified(field);
            foreach (var field in _announced) EditContext.MarkAsUnmodified(field);
            _announced.Clear();
            return;
        }
        _unannounced.RemoveAll(p => p == path || p.StartsWith(path + "[", StringComparison.Ordinal));
        foreach (var (field, fieldPath) in paths)
        {
            if (fieldPath == path || fieldPath.StartsWith(path + "[", StringComparison.Ordinal)) EditContext.MarkAsUnmodified(field);
        }
    }

    private object? CurrentValue(string path)
    {
        if (!FormEngine.TryParseCellPath(path, out var list, out var row, out var column)) return _engine.GetValue(path);
        var rows = _engine.GetArrayItems(list);
        return row < rows.Count ? rows[row].GetValueOrDefault(column) : null;
    }

    // Writes the errors the form shows into the store, and tells the edit context only when they changed: a keystroke that changes no message renders nothing.
    private void Sync()
    {
        if (_disposed) return;
        var wanted = new Dictionary<FieldIdentifier, List<string>>();
        foreach (var (path, message) in _engine.Errors)
        {
            var id = _engine.IsFormLevelKey(path) ? new FieldIdentifier(EditContext.Model, string.Empty) : FieldIdentifierFor(path);
            if (!wanted.TryGetValue(id, out var messages)) wanted[id] = messages = [];
            messages.Add(message);
        }
        if (wanted.Count == _shown.Count && wanted.All(w => _shown.TryGetValue(w.Key, out var shown) && shown.SequenceEqual(w.Value, StringComparer.Ordinal)))
        {
            return;
        }
        _store.Clear();
        foreach (var (id, messages) in wanted) _store.Add(id, messages);
        _shown = wanted.ToDictionary(w => w.Key, w => w.Value.ToArray());
        EditContext.NotifyValidationStateChanged();
    }

    private Dictionary<FieldIdentifier, string> Paths()
    {
        if (_paths is not null) return _paths;
        var paths = new Dictionary<FieldIdentifier, string>();
        foreach (var field in FormPostBinder.Bindable(_engine.AllFields))
        {
            paths.TryAdd(FieldIdentifierFor(field.Key), field.Key);
            if (field.Kind is not (FormFieldKind.ArrayList or FormFieldKind.ArrayTable)) continue;
            var rows = _engine.GetArrayItems(field.Key).Count;
            foreach (var column in FormPostBinder.Bindable(field.Fields ?? []))
            {
                for (var row = 0; row < rows; row++)
                {
                    var cell = FormEngine.CellPath(field.Key, row, column.Key);
                    paths.TryAdd(FieldIdentifierFor(cell), cell);
                }
            }
        }
        return _paths = paths;
    }
}
