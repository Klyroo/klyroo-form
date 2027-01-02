using System.Collections.Concurrent;
using System.Globalization;

namespace Klyroo.Form;

internal sealed partial class FormEngine : IDisposable
{
    private readonly Dictionary<string, object?> _state = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object?> _initialSnapshot = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _validationErrors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Message, bool Blocking)> _customErrors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _touchedPaths = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<NodeKey, string> _cellErrors = new();
    private readonly HashSet<NodeKey> _touchedCells = [];
    private readonly Dictionary<string, List<FormOptionItem>> _createdOptions = new(StringComparer.Ordinal);
    private bool _navigating;
    private readonly ConcurrentDictionary<NodeKey, AsyncResult> _asyncResults = new();
    private readonly ConcurrentDictionary<NodeKey, CancellationTokenSource> _pendingValidations = new();
    private readonly ConcurrentDictionary<NodeKey, BackgroundRun> _backgroundRuns = new();

    // Owner is the public controller that wraps this engine: the delegates of a schema receive it, not the engine.
    // The owner holds the engine in a field before Start runs, because a default factory or a skip condition may call back into the owner.
    internal FormEngine(FormDefinition schema, object? owner = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        Schema = schema;
        Owner = owner;
    }

    internal FormEngine Start(IReadOnlyDictionary<string, object?>? initialInput)
    {
        InitializeState(initialInput);
        CurrentStepIndex = FirstReachableStepIndex();
        return this;
    }

    internal object? Owner { get; }

    private static int _instances;

    // The prefix of the element ids of this form, unique per engine: two forms with the same field keys can be on one page.
    internal string IdPrefix { get; } = $"kly-ff-{Interlocked.Increment(ref _instances)}-";

    internal event Action? Changed;

    // Raises Changed for a change of what the components show that is not form data, such as the selected tab.
    internal void NotifyChanged() => Changed?.Invoke();

    // Raised after the value of a field (its key) or of a cell of a list (its path, see CellPath) changes, before Changed, and with the key of a list when
    // a row is added or removed. A write of the value the field already holds raises nothing.
    internal event Action<string>? ValueChanged;

    // Raised, before Changed, when values go back to their baseline: with the key of a field reset alone, or null for the whole form (a reset, a new model).
    internal event Action<string?>? ValuesReset;

    // A list written back as the same instance may have been changed in place, so it counts as a change.
    private static bool ValueDiffers(object? before, object? after) =>
        !ValuesEqual(before, after) || (ReferenceEquals(before, after) && after is System.Collections.IList);

    internal FormDefinition Schema { get; }

    private FormMessages? _messages;
    private bool _messagesExplicit;

    internal FormMessages Messages
    {
        get => _messages ?? Schema.Messages ?? FormMessages.Default;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _messagesExplicit = true;
            ApplyMessages(value);
        }
    }

    // What a component does for its locale: only when neither the schema nor the code chose the language.
    internal void UseLocaleMessages(FormMessages messages)
    {
        if (_messagesExplicit || Schema.Messages is not null) return;
        ApplyMessages(messages);
    }

    private void ApplyMessages(FormMessages messages)
    {
        if (ReferenceEquals(Messages, messages)) return;
        _messages = messages;
        foreach (var field in ActiveFields.Where(f => _validationErrors.ContainsKey(f.Key)).ToList())
        {
            ValidateFieldCore(field);
        }
        foreach (var cell in _cellErrors.Keys.ToList())
        {
            if (FindCell(cell.Field, cell.Row!, cell.Column!) is { } target) ValidateTarget(target);
        }
        Changed?.Invoke();
    }
    internal int CurrentStepIndex { get; private set; }
    internal bool IsSubmitting { get; private set; }
    internal bool IsStepped => Schema.Steps.Count > 0;
    internal StepNode? CurrentStep => IsStepped && CurrentStepIndex < Schema.Steps.Count ? Schema.Steps[CurrentStepIndex] : null;
    internal bool IsFirstStep
    {
        get
        {
            if (!IsStepped) return true;
            for (var i = 0; i < CurrentStepIndex && i < Schema.Steps.Count; i++)
            {
                if (!IsStepSkipped(i)) return false;
            }
            return true;
        }
    }
    internal bool IsLastStep
    {
        get
        {
            if (!IsStepped) return true;
            for (var i = CurrentStepIndex + 1; i < Schema.Steps.Count; i++)
            {
                if (!IsStepSkipped(i)) return false;
            }
            return true;
        }
    }

    internal IReadOnlyDictionary<string, object?> InternalState => _state;

    internal IReadOnlyList<string> DirtyPaths
    {
        get
        {
            var allKeys = _state.Keys.Union(_initialSnapshot.Keys, StringComparer.Ordinal);
            var dirty = new List<string>();
            foreach (var key in allKeys)
            {
                if (IsFieldDirty(key))
                {
                    dirty.Add(key);
                }
            }
            return dirty;
        }
    }

    internal bool IsDirty
    {
        get
        {
            foreach (var key in _state.Keys)
            {
                if (IsFieldDirty(key)) return true;
            }
            foreach (var key in _initialSnapshot.Keys)
            {
                if (!_state.ContainsKey(key) && IsFieldDirty(key)) return true;
            }
            return false;
        }
    }

    // Whether one key is in DirtyPaths, without computing the others: the renderer asks it for every field on every render.
    internal bool IsFieldDirty(string key)
    {
        if (IsDirtyIgnored(key)) return false;
        _state.TryGetValue(key, out var cur);
        _initialSnapshot.TryGetValue(key, out var init);
        return !ValuesEqual(cur, init);
    }

    private bool IsDirtyIgnored(string key)
    {
        if (Schema.IgnoreDirtyPaths is not { Count: > 0 } ignored) return false;
        foreach (var ig in ignored)
        {
            if (key.StartsWith(ig, StringComparison.Ordinal) && (key.Length == ig.Length || key[ig.Length] == '.')) return true;
        }
        return false;
    }

    internal IReadOnlyDictionary<string, string> Errors
    {
        get
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (path, msg) in _validationErrors)
            {
                if (_touchedPaths.Contains(path))
                {
                    result[path] = msg;
                }
            }
            if (!_cellErrors.IsEmpty)
            {
                var active = new ActiveCells(this);
                foreach (var (cell, msg) in _cellErrors)
                {
                    if (_touchedCells.Contains(cell) && active.TryGetPath(cell, out var path))
                    {
                        result[path] = msg;
                    }
                }
            }
            foreach (var (path, (msg, _)) in _customErrors)
            {
                result[path] = msg;
            }
            return result;
        }
    }

    internal bool HasBlockingErrors
    {
        get
        {
            if (_customErrors.Values.Any(e => e.Blocking)) return true;
            if (_validationErrors.IsEmpty && _cellErrors.IsEmpty) return false;
            var activeKeys = ActiveFields.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
            if (_validationErrors.Keys.Any(activeKeys.Contains)) return true;
            return !_cellErrors.IsEmpty && _cellErrors.Keys.Any(new ActiveCells(this).Contains);
        }
    }

    private IReadOnlyList<FieldNode>? _allFields;
    private Dictionary<string, FieldNode>? _fieldsByKey;

    // The definition is immutable, so its leaves are worked out once: SetValue looks a field up on every keystroke.
    internal IReadOnlyList<FieldNode> AllFields => _allFields ??=
        IsStepped ? Schema.Steps.SelectMany(s => FlattenFields(s.Fields)).ToList().AsReadOnly()
        : Schema.Sections.Count > 0 ? Schema.Sections.SelectMany(s => FlattenFields(s.Fields)).ToList().AsReadOnly()
        : FlattenFields(Schema.Fields).ToList().AsReadOnly();

    internal IReadOnlyList<FieldNode> ActiveFields
    {
        get
        {
            var result = new List<FieldNode>();
            if (IsStepped)
            {
                for (var i = 0; i < Schema.Steps.Count; i++)
                {
                    if (i == CurrentStepIndex || !IsStepSkipped(i)) CollectActive(Schema.Steps[i].Fields, result);
                }
            }
            else if (Schema.Sections.Count > 0)
            {
                foreach (var section in Schema.Sections)
                {
                    if (IsSectionVisible(section)) CollectActive(section.Fields, result);
                }
            }
            else
            {
                CollectActive(Schema.Fields, result);
            }
            return result;
        }
    }

    internal IReadOnlyList<FieldNode> CurrentVisibleTopFields
    {
        get
        {
            var source = IsStepped ? (CurrentStep?.Fields ?? [])
                : Schema.Sections.Count > 0 ? Schema.Sections.Where(IsSectionVisible).SelectMany(s => s.Fields).ToList()
                : Schema.Fields;
            return source.Where(f => ShouldRenderField(f)).ToList();
        }
    }

    internal object? GetValue(string path) =>
        _state.TryGetValue(path, out var val) ? val : null;

    internal T? GetValue<T>(string path) =>
        FormValueConverter.TryConvert<T>(GetValue(path), out var value) ? value : default;

    internal bool TryGetValue<T>(string path, out T? value) =>
        FormValueConverter.TryConvert(GetValue(path), out value);

    internal object? GetInitialValue(string path) =>
        _initialSnapshot.TryGetValue(path, out var val) ? val : null;

    internal void SetValue(string path, object? value, bool markTouched = false)
    {
        var field = FindField(path);
        // Nobody writes a computed field: it always holds what the other fields make of it.
        if (field?.Compute is not null)
        {
            if (markTouched) _touchedPaths.Add(path);
            AfterComputed(Recompute());
            Changed?.Invoke();
            return;
        }
        var changed = ValueChanged is not null && (!_state.TryGetValue(path, out var before) || ValueDiffers(before, value));
        _state[path] = value;
        _customErrors.Remove(path);
        RemoveCellState(path);
        PruneCellChecks(path);
        var computed = Recompute();

        if (markTouched || field?.Trigger == FormValidationTrigger.Input)
        {
            _touchedPaths.Add(path);
        }

        if (field?.Trigger == FormValidationTrigger.Submit)
        {
            _validationErrors.TryRemove(path, out _);
        }
        else if (_touchedPaths.Contains(path) && field is not null)
        {
            ValidateField(field);
        }

        field?.Watch?.Invoke(value, this);
        RevalidateDependents(new NodeKey(path));
        if (field is not null && field.AsyncValidators is { Count: > 0 })
        {
            if (field.Trigger != FormValidationTrigger.Submit && _touchedPaths.Contains(path)) ScheduleAsyncValidation(new Target(field));
            else CancelPendingValidation(new NodeKey(path));
        }
        if (changed) ValueChanged?.Invoke(path);
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(path));
        Changed?.Invoke();
    }

    internal void MarkTouched(string path)
    {
        _touchedPaths.Add(path);
        var field = FindField(path);
        if (field is not null && field.Trigger != FormValidationTrigger.Submit)
        {
            ValidateField(field);
            if (field.AsyncValidators is { Count: > 0 }) ScheduleAsyncValidation(new Target(field));
        }
        Changed?.Invoke();
    }

    internal void ResetField(string path)
    {
        _state.TryGetValue(path, out var before);
        _initialSnapshot.TryGetValue(path, out var init);
        var restored = CloneValue(init);
        _state[path] = restored;
        _validationErrors.TryRemove(path, out _);
        _customErrors.Remove(path);
        _touchedPaths.Remove(path);
        RemoveCellState(path);
        PruneCellChecks(path);
        CancelPendingValidation(new NodeKey(path));
        _asyncResults.TryRemove(new NodeKey(path), out _);
        var computed = Recompute();
        if (!ValuesEqual(before, restored))
        {
            FindField(path)?.Watch?.Invoke(restored, this);
            RevalidateDependents(new NodeKey(path));
        }
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(path));
        ValuesReset?.Invoke(path);
        Changed?.Invoke();
    }

    internal void ResetSection(string sectionKey)
    {
        var section = Schema.Sections.FirstOrDefault(s => s.Key == sectionKey);
        if (section is null) return;
        foreach (var field in FlattenFields(section.Fields))
        {
            ResetField(field.Key);
        }
        Changed?.Invoke();
    }

    internal void SetError(string path, string message, bool blocking = false)
    {
        _customErrors[path] = (message, blocking);
        _touchedPaths.Add(path);
        Changed?.Invoke();
    }

    internal void ClearError(string? path = null)
    {
        if (path is null)
        {
            _customErrors.Clear();
            _validationErrors.Clear();
            _cellErrors.Clear();
        }
        else
        {
            _customErrors.Remove(path);
            _validationErrors.TryRemove(path, out _);
            RemoveCellErrors(path);
        }
        Changed?.Invoke();
    }

    // The entry of Errors for one path, without building the others: the renderer asks it for every field on every render. A custom error wins, then the error
    // of a touched cell in effect, then the validation error of a touched field, as in Errors.
    internal string? GetError(string path)
    {
        if (_customErrors.TryGetValue(path, out var custom)) return custom.Message;
        if (!_cellErrors.IsEmpty && TryParseCellPath(path, out var list, out var row, out var column) && GetArrayItemError(list, row, column) is { } cellError)
        {
            return cellError;
        }
        return _validationErrors.TryGetValue(path, out var error) && _touchedPaths.Contains(path) ? error : null;
    }

    // The state of a field is asked in the scope of the form, the state of a cell in the scope of its row.
    internal bool ShouldRenderField(FieldNode field, FormScope? scope = null) =>
        !field.Ignore && (field.Condition is null || field.Condition(scope ?? this));

    internal bool IsSectionVisible(SectionNode section) =>
        section.Condition is null || section.Condition(this);

    internal bool IsFieldRequired(FieldNode field, FormScope? scope = null) =>
        field.Required || (field.RequiredWhen is not null && field.RequiredWhen(scope ?? this));

    internal bool IsFieldDisabled(FieldNode field, FormScope? scope = null) =>
        IsSubmitting || field.Disabled || field.Compute is not null || (field.DisabledWhen is not null && field.DisabledWhen(scope ?? this));

    internal IReadOnlyList<FormOptionItem> GetFieldOptions(FieldNode field, FormScope? scope = null)
    {
        var baseOpts = field.OptionsLoader is not null
            ? OptionsOf(field, scope ?? this).Items
            : field.OptionsFactory is not null
            ? field.OptionsFactory(scope ?? this)
            : (field.Options ?? []);
        if (_createdOptions.TryGetValue(field.Key, out var extra) && extra.Count > 0)
        {
            return baseOpts.Concat(extra).ToList();
        }
        return baseOpts;
    }

    internal FormOptionItem? CreateFieldOption(FieldNode field, string label)
    {
        if (string.IsNullOrWhiteSpace(label) || field.OnCreateOption is null) return null;
        var created = field.OnCreateOption(label.Trim());
        if (created is null) return null;
        if (!_createdOptions.TryGetValue(field.Key, out var list))
        {
            list = [];
            _createdOptions[field.Key] = list;
        }
        if (list.All(o => o.Value != created.Value))
        {
            list.Add(created);
        }
        if (field.Multiple)
        {
            var cur = GetValue<IReadOnlyList<string>>(field.Key)?.ToList() ?? [];
            if (!cur.Contains(created.Value, StringComparer.Ordinal))
            {
                cur.Add(created.Value);
                SetValue(field.Key, cur, markTouched: true);
            }
        }
        else
        {
            SetValue(field.Key, created.Value, markTouched: true);
        }
        return created;
    }

    internal bool Validate(bool currentStepOnly = false)
    {
        var active = ActiveFields;
        var activeKeys = active.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var key in _validationErrors.Keys.Where(k => !activeKeys.Contains(k)).ToList())
        {
            _validationErrors.TryRemove(key, out _);
        }
        foreach (var cell in _cellErrors.Keys.Where(c => !activeKeys.Contains(c.Field)).ToList())
        {
            _cellErrors.TryRemove(cell, out _);
        }

        IReadOnlyList<FieldNode> fieldsToValidate = active;
        if (currentStepOnly && CurrentStep is not null)
        {
            var stepFields = new List<FieldNode>();
            CollectActive(CurrentStep.Fields, stepFields);
            fieldsToValidate = stepFields;
        }

        foreach (var field in fieldsToValidate)
        {
            _touchedPaths.Add(field.Key);
            ValidateFieldCore(field);
            if (IsList(field)) ValidateArrayCells(field);
        }

        Changed?.Invoke();
        var scopeKeys = fieldsToValidate.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var hasErrors = fieldsToValidate.Any(f =>
            _validationErrors.ContainsKey(f.Key)
            || _cellErrors.Keys.Any(c => c.Field == f.Key))
            || _customErrors.Any(e => e.Value.Blocking && (IsFormLevelKey(e.Key) || scopeKeys.Contains(BaseKey(e.Key))));
        return !hasErrors;
    }

    private void ValidateField(FieldNode field) => ValidateTarget(new Target(field));

    private void ValidateFieldCore(FieldNode field) => ValidateTargetCore(new Target(field));

    // Validates a field or a cell that may be out of effect: it then has no error.
    private void ValidateTarget(Target target)
    {
        if (IsInEffect(target)) ValidateTargetCore(target);
        else SetValidationError(target, null);
    }

    private void ValidateTargetCore(Target target) => SetValidationError(target, CheckValue(target, ValueOf(target)));

    private void SetValidationError(Target target, string? error)
    {
        if (target.List is null)
        {
            if (error is null) _validationErrors.TryRemove(target.Node.Key, out _);
            else _validationErrors[target.Node.Key] = error;
        }
        else if (error is null) _cellErrors.TryRemove(target.Key, out _);
        else _cellErrors[target.Key] = error;
    }

    // After a value changes, validate again the touched fields and cells that show an error (so stale errors clear and HasBlockingErrors is right) and the
    // touched ones that declare the changed key in DependsOn, or the changed column of their row in DependsOnColumns (so a new mismatch shows). The changed
    // field itself is left alone. For a cell, changed names the list, the row and the column.
    private void RevalidateDependents(NodeKey changed)
    {
        if (Schema.ValidateMode == FormValidationMode.None) return;
        foreach (var field in ActiveFields)
        {
            if (field.Key != changed.Field && field.Trigger != FormValidationTrigger.Submit && _touchedPaths.Contains(field.Key))
            {
                Revalidate(new Target(field), DependsOnKey(field, changed.Field));
            }
            if (!IsList(field)) continue;
            foreach (var child in Columns(field))
            {
                if (child.Trigger == FormValidationTrigger.Submit) continue;
                var dependent = DependsOnKey(child, changed.Field);
                var readsColumn = changed.Column is { } column && field.Key == changed.Field && child.DependsOnColumns is { } columns && columns.Contains(column, StringComparer.Ordinal);
                if (!dependent && !readsColumn && _cellErrors.IsEmpty) continue;
                foreach (var row in GetArrayItems(field.Key))
                {
                    var cell = new Target(child, field, row);
                    if (_touchedCells.Contains(cell.Key)) Revalidate(cell, dependent || (readsColumn && ReferenceEquals(row, changed.Row)));
                }
            }
        }
    }

    private void Revalidate(Target target, bool dependent)
    {
        var hasError = target.List is null ? _validationErrors.ContainsKey(target.Node.Key) : _cellErrors.ContainsKey(target.Key);
        if (!dependent && !hasError) return;
        ValidateTarget(target);
        // The result of its asynchronous rules was for the old value of the field or column it reads: check again.
        if (dependent && target.Node.AsyncValidators is { Count: > 0 }) ScheduleAsyncValidation(target);
    }

    private static bool DependsOnKey(FieldNode field, string key) =>
        field.DependsOn is { Count: > 0 } deps && deps.Contains(key, StringComparer.Ordinal);

    // The first failing check of a value against the rules of a field, or null. The result of an asynchronous rule counts once it is known for this value.
    private string? CheckValue(Target target, object? val) =>
        CheckValueSync(target, val) ?? CachedAsyncError(target, val);

    // The rules of the field first, so their own messages win, then whether the control holds a value of the type of the member at all. The second check is not a
    // rule and does not depend on the validation mode: a form that is written to a model cannot write text that is not a value.
    private string? CheckValueSync(Target target, object? val) =>
        CheckRules(target.Node, val, ScopeOf(target)) ?? (target.Node.ControlCheck is { } check && !IsEmptyValue(val) && check(val) is not null ? Messages.InvalidValue : null);

    private string? CheckRules(FieldNode field, object? val, FormScope scope)
    {
        if (Schema.ValidateMode == FormValidationMode.None) return null;
        var isEmpty = IsEmptyValue(val);

        if (Schema.ValidateMode is FormValidationMode.All or FormValidationMode.RequiredOnly
            && IsFieldRequired(field, scope) && IsMissingValue(field, val))
        {
            return field.RequiredMessage ?? Messages.Required;
        }

        if (Schema.ValidateMode == FormValidationMode.RequiredOnly) return null;

        // Number bounds
        // The bounds are doubles and the value may be a decimal or a long: they are compared exactly, and as doubles only for a value that is no exact number.
        if (field.Kind == FormFieldKind.Number && !isEmpty)
        {
            if (field.Min is { } min && CompareToBound(val, min) is < 0)
            {
                return Messages.MinValue(min.ToString(CultureInfo.InvariantCulture));
            }
            if (field.Max is { } max && CompareToBound(val, max) is > 0)
            {
                return Messages.MaxValue(max.ToString(CultureInfo.InvariantCulture));
            }
        }

        // Text length
        if (field.MaxLength is { } maxLength && val is string text && text.Length > maxLength)
        {
            return Messages.MaxLength(maxLength);
        }

        // Date range order
        if (field.Kind == FormFieldKind.DateRange && val is IReadOnlyList<string> { Count: 2 } range
            && DateOnly.TryParseExact(range[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            && DateOnly.TryParseExact(range[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
            && end < start)
        {
            return Messages.DateRangeOrder;
        }

        // Password requirements
        if (field.Kind == FormFieldKind.Password && !isEmpty && field.PasswordRequirements is { Count: > 0 })
        {
            var str = val?.ToString() ?? "";
            foreach (var req in field.PasswordRequirements)
            {
                if (!req.Validate(str))
                {
                    return req.Label;
                }
            }
        }

        // Files
        if (field.Kind == FormFieldKind.File && !isEmpty && CheckFiles(field, val) is { } fileError)
        {
            return fileError;
        }

        // Custom validators
        if (field.Validators is { Count: > 0 })
        {
            foreach (var rule in field.Validators)
            {
                if (!rule.Validate(val, scope))
                {
                    return rule.ValueMessage?.Invoke(Messages, val) ?? rule.LocalizedMessage?.Invoke(Messages) ?? rule.Message;
                }
            }
        }
        return null;
    }

    private string? CheckFiles(FieldNode field, object? val)
    {
        var files = val switch
        {
            FormFileValue single => [single],
            IEnumerable<FormFileValue> many => many.ToList(),
            _ => new List<FormFileValue>(),
        };
        if (!field.Multiple && files.Count > 1) return Messages.SingleFileOnly;
        if (field.MaxFiles is { } most && files.Count > most) return Messages.TooManyFiles(most);
        foreach (var file in files)
        {
            if (!file.Matches(field.Accept)) return Messages.FileTypeNotAllowed(file.Name, field.Accept!);
            var max = field.MaxFileSize ?? FormFileValue.DefaultMaxSize;
            if (file.Size > max) return Messages.FileTooLarge(file.Name, Messages.FileSize(max));
        }
        if (field.MaxTotalBytes is { } total && files.Sum(f => f.Size) > total) return Messages.FilesTooLarge(Messages.FileSize(total));
        return null;
    }

    internal IReadOnlyDictionary<string, object?> BuildOutput()
    {
        var output = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in ActiveFields)
        {
            if (field.OmitFromOutput)
            {
                continue;
            }
            var val = CloneValue(GetValue(field.Key));
            if (field.Kind is FormFieldKind.ArrayList or FormFieldKind.ArrayTable
                && field.Fields is { Count: > 0 } columns
                && val is List<Dictionary<string, object?>> rows)
            {
                // Hidden and omitted cells leave the rows, like hidden and omitted fields leave the output. The conditions read the row of the form, not its copy.
                var live = GetArrayItems(field.Key);
                for (var i = 0; i < rows.Count; i++)
                {
                    var scope = new FormScope(this, field.Key, live[i]);
                    foreach (var column in columns)
                    {
                        if (column.OmitFromOutput || column.Condition?.Invoke(scope) == false) rows[i].Remove(column.Key);
                    }
                }
            }
            if (field.TransformOutput is not null)
            {
                val = field.TransformOutput(val);
            }
            output[field.Key] = val;
        }
        return output;
    }

    internal async Task<bool> NextStepAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsStepped || IsLastStep || IsSubmitting || _navigating) return false;
        _navigating = true;
        ClearFormNotice();
        try
        {
            var valid = HasAsyncWork(currentStepOnly: true)
                ? await ValidateAsync(currentStepOnly: true, cancellationToken)
                : Validate(currentStepOnly: true);
            if (!valid)
            {
                SubmitFailed = true;
                SubmitFailureCount++;
                Changed?.Invoke();
                return false;
            }

            if (Schema.OnBeforeNext is not null)
            {
                var ok = await Schema.OnBeforeNext(this, CurrentStepIndex, cancellationToken);
                if (!ok) return false;
            }

            var nextIdx = CurrentStepIndex + 1;
            while (nextIdx < Schema.Steps.Count && IsStepSkipped(nextIdx))
            {
                nextIdx++;
            }
            if (nextIdx >= Schema.Steps.Count) return false;

            CurrentStepIndex = nextIdx;
            ClearValidationState();
            SubmitFailed = false;
            Changed?.Invoke();
            return true;
        }
        finally
        {
            _navigating = false;
        }
    }

    internal async Task<bool> PreviousStepAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsStepped || IsFirstStep || IsSubmitting || _navigating) return false;
        _navigating = true;
        try
        {
            if (Schema.OnBeforePrevious is not null)
            {
                var ok = await Schema.OnBeforePrevious(this, CurrentStepIndex, cancellationToken);
                if (!ok) return false;
            }

            var prevIdx = CurrentStepIndex - 1;
            while (prevIdx >= 0 && IsStepSkipped(prevIdx))
            {
                prevIdx--;
            }
            if (prevIdx < 0) return false;

            CurrentStepIndex = prevIdx;
            ClearValidationState();
            SubmitFailed = false;
            Changed?.Invoke();
            return true;
        }
        finally
        {
            _navigating = false;
        }
    }

    internal Task<bool> SubmitAsync(CancellationToken cancellationToken = default) => SubmitCoreAsync(null, cancellationToken);

    internal Task<bool> SubmitAsync(Func<FormEngine, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return SubmitCoreAsync(handler, cancellationToken);
    }

    private async Task<bool> SubmitCoreAsync(Func<FormEngine, CancellationToken, Task<bool>>? handler, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsSubmitting || _navigating) return false;
        ClearFormNotice();
        // Waiting for an asynchronous rule is part of the submission: a second submit during that wait must be refused too.
        var waits = HasAsyncWork(currentStepOnly: false);
        if (waits)
        {
            IsSubmitting = true;
            Changed?.Invoke();
        }
        var succeeded = false;
        var cancelled = false;
        try
        {
            var valid = waits ? await ValidateAsync(currentStepOnly: false, cancellationToken) : Validate(currentStepOnly: false);
            if (!valid) return false;

            if (!IsSubmitting)
            {
                IsSubmitting = true;
                Changed?.Invoke();
            }

            // Cancelled before anything was done outside the form. From OnSubmit on, only the code that gets the token stops for it: what it did stays done.
            cancellationToken.ThrowIfCancellationRequested();
            if (Schema.OnBeforeSubmit is not null)
            {
                var allowed = await Schema.OnBeforeSubmit(this, cancellationToken);
                if (!allowed) return false;
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (Schema.OnSubmit is not null)
            {
                await Schema.OnSubmit(this, cancellationToken);
            }

            var submitted = CloneState();
            if (handler is not null && !await handler(this, cancellationToken))
            {
                return false;
            }

            // Rebaseline dirty snapshot on success, with what the handler was given and not with what the state became since.
            RetakeSnapshot(submitted);
            succeeded = true;
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            IsSubmitting = false;
            // A submission the caller called off is not a refused one: there is nothing to correct.
            if (!cancelled)
            {
                SubmitFailed = !succeeded;
                if (!succeeded) SubmitFailureCount++;
            }
            Changed?.Invoke();
        }
    }

    private Dictionary<string, object?> CloneState()
    {
        var copy = new Dictionary<string, object?>(_state.Count, StringComparer.Ordinal);
        foreach (var (k, v) in _state)
        {
            copy[k] = CloneValue(v);
        }
        return copy;
    }

    private void RetakeSnapshot(Dictionary<string, object?> values)
    {
        _initialSnapshot.Clear();
        foreach (var (k, v) in values)
        {
            _initialSnapshot[k] = v;
        }
    }

    internal void Reset(IReadOnlyDictionary<string, object?>? newInput = null)
    {
        ClearValidationState();
        _customErrors.Clear();
        SubmitFailed = false;
        SubmitFailureCount = 0;
        CancelAllPendingValidations();
        _asyncResults.Clear();
        CurrentStepIndex = 0;
        InitializeState(newInput);
        CurrentStepIndex = FirstReachableStepIndex();
        ValuesReset?.Invoke(null);
        Changed?.Invoke();
    }

    internal IReadOnlyList<FormPageSectionState> GetSectionStates()
    {
        var result = new List<FormPageSectionState>();
        var dirtySet = DirtyPaths.ToHashSet(StringComparer.Ordinal);
        var cells = _cellErrors.IsEmpty ? null : new ActiveCells(this);
        foreach (var section in Schema.Sections.Where(IsSectionVisible))
        {
            var leaves = new List<FieldNode>();
            CollectActive(section.Fields, leaves);
            var reqCount = 0;
            var missingCount = 0;
            var hasError = false;
            var isDirty = false;
            var hasProvided = false;

            foreach (var leaf in leaves)
            {
                var val = GetValue(leaf.Key);
                var empty = IsEmptyValue(val);
                if (!empty) hasProvided = true;
                if (IsFieldRequired(leaf))
                {
                    reqCount++;
                    if (IsMissingValue(leaf, val)) missingCount++;
                }
                if (_validationErrors.ContainsKey(leaf.Key) || _customErrors.ContainsKey(leaf.Key)
                    || (cells is not null && _cellErrors.Keys.Any(c => c.Field == leaf.Key && cells.Contains(c))))
                {
                    hasError = true;
                }
                if (dirtySet.Contains(leaf.Key))
                {
                    isDirty = true;
                }
            }

            var status = hasError ? FormPageSectionStatus.Invalid
                : missingCount > 0 ? FormPageSectionStatus.Pending
                : (section.Optional && !hasProvided) ? FormPageSectionStatus.Optional
                : FormPageSectionStatus.Complete;

            result.Add(new FormPageSectionState(
                section.Key,
                section.Label,
                section.Description,
                section.Optional,
                reqCount,
                missingCount,
                isDirty,
                status));
        }
        return result;
    }

    private void InitializeState(IReadOnlyDictionary<string, object?>? input)
    {
        _state.Clear();
        _initialSnapshot.Clear();

        if (input is not null)
        {
            foreach (var (k, v) in input)
            {
                _state[k] = CloneValue(v);
            }
        }

        foreach (var field in AllFields)
        {
            if (field.Ignore || IsStateless(field.Kind)) continue;
            if (_state.TryGetValue(field.Key, out var existing) && existing is not null)
            {
                if (field.TransformInput is not null)
                {
                    _state[field.Key] = field.TransformInput(existing);
                }
            }
            else
            {
                var def = field.DefaultFactory is not null ? field.DefaultFactory(this) : field.DefaultValue;
                if (def is null && field.Kind is FormFieldKind.ArrayList or FormFieldKind.ArrayTable)
                {
                    def = new List<Dictionary<string, object?>>();
                }
                _state[field.Key] = CloneValue(def);
            }
        }

        // The baseline holds the computed values too, so a model that was saved with others is not dirty before anything was typed.
        Recompute();
        _staleChoices.Clear();

        foreach (var (k, v) in _state)
        {
            _initialSnapshot[k] = CloneValue(v);
        }
    }

    // Puts every value back to the baseline snapshot (the creation, the last Reset with a state, or the last successful submission) and clears errors and
    // touched state. Unlike Reset(input) it does not run TransformInput again on values that were transformed once already.
    internal void ResetToSnapshot()
    {
        ClearValidationState();
        _customErrors.Clear();
        SubmitFailed = false;
        SubmitFailureCount = 0;
        CancelAllPendingValidations();
        _asyncResults.Clear();
        _state.Clear();
        foreach (var (k, v) in _initialSnapshot) _state[k] = CloneValue(v);
        _staleChoices.Clear();
        CurrentStepIndex = FirstReachableStepIndex();
        ValuesReset?.Invoke(null);
        Changed?.Invoke();
    }

    private void ClearValidationState()
    {
        _validationErrors.Clear();
        _touchedPaths.Clear();
        _cellErrors.Clear();
        _touchedCells.Clear();
    }

    // Puts the form on a step without validating, for a form whose step comes from outside (a static post says which step it showed). A step that does not
    // exist or is skipped now is refused.
    internal bool GoToStep(int index)
    {
        if (!IsStepped || index < 0 || index >= Schema.Steps.Count || IsStepSkipped(index)) return false;
        if (index == CurrentStepIndex) return true;
        CurrentStepIndex = index;
        Changed?.Invoke();
        return true;
    }

    private bool IsStepSkipped(int index) =>
        Schema.Steps[index].SkipWhen?.Invoke(this) == true;

    private int FirstReachableStepIndex()
    {
        for (var i = 0; i < Schema.Steps.Count; i++)
        {
            if (!IsStepSkipped(i)) return i;
        }
        return 0;
    }

    // The first field with the key, as a search of AllFields in order would find it.
    private FieldNode? FindField(string key)
    {
        if (_fieldsByKey is null)
        {
            var index = new Dictionary<string, FieldNode>(StringComparer.Ordinal);
            foreach (var field in AllFields) index.TryAdd(field.Key, field);
            _fieldsByKey = index;
        }
        return _fieldsByKey.GetValueOrDefault(key);
    }

    // The repeatable list with the key, or null.
    internal FieldNode? FindList(string key) => FindField(key) is { } field && IsList(field) ? field : null;

    private void CollectActive(IEnumerable<FieldNode> fields, List<FieldNode> result)
    {
        foreach (var field in fields)
        {
            if (!ShouldRenderField(field)) continue;
            if (field.Kind == FormFieldKind.Tabs)
            {
                foreach (var tab in field.Tabs ?? [])
                {
                    if (tab.Condition is null || tab.Condition(this)) CollectActive(tab.Fields, result);
                }
            }
            else if (IsContainer(field.Kind))
            {
                CollectActive(field.Fields ?? [], result);
            }
            else if (!IsStateless(field.Kind))
            {
                result.Add(field);
            }
        }
    }

    private static IEnumerable<FieldNode> FlattenFields(IEnumerable<FieldNode> fields)
    {
        foreach (var field in fields)
        {
            if (field.Ignore) continue;
            if (field.Kind == FormFieldKind.Tabs)
            {
                foreach (var tab in field.Tabs ?? [])
                {
                    foreach (var child in FlattenFields(tab.Fields))
                    {
                        yield return child;
                    }
                }
            }
            else if (IsContainer(field.Kind))
            {
                foreach (var child in FlattenFields(field.Fields ?? []))
                {
                    yield return child;
                }
            }
            else
            {
                yield return field;
            }
        }
    }

    internal static bool IsStateless(FormFieldKind kind) =>
        kind is FormFieldKind.Info or FormFieldKind.Divider or FormFieldKind.Section or FormFieldKind.Button;

    internal static bool IsContainer(FormFieldKind kind) =>
        kind is FormFieldKind.Group or FormFieldKind.Card or FormFieldKind.Object or FormFieldKind.Tabs;

    internal static bool IsEmptyValue(object? value) => value switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        System.Collections.ICollection c => c.Count == 0,
        IEnumerable<object?> e => !e.Any(),
        _ => false,
    };

    // A required checkbox or switch is a consent: it is satisfied only when checked. A required date range needs both dates.
    private static bool IsMissingValue(FieldNode field, object? value) =>
        IsEmptyValue(value)
        || (field.Kind is FormFieldKind.Checkbox or FormFieldKind.Switch && value is not true)
        || (field.Kind == FormFieldKind.DateRange && (value is not IReadOnlyList<string> { Count: 2 } range || range.Any(string.IsNullOrWhiteSpace)));

    // The sign of (value - bound) with every digit of the value, or null when the value is no number.
    private static int? CompareToBound(object? val, double bound)
    {
        if (FormValueConverter.TryCompareToBound(val, bound, out var sign)) return sign;
        return TryConvertDouble(val, out var d) && !double.IsNaN(d) ? d.CompareTo(bound) : null;
    }

    private static bool TryConvertDouble(object? val, out double d)
    {
        switch (val)
        {
            case double dbl:
                d = dbl;
                return true;
            case int i:
                d = i;
                return true;
            case long l:
                d = l;
                return true;
            case decimal m:
                d = (double)m;
                return true;
            default:
                return double.TryParse(val?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
        }
    }

    private static object? CloneValue(object? value)
    {
        if (value is List<Dictionary<string, object?>> dictList)
        {
            return dictList.Select(d => RowOrigin.Carry(d, new Dictionary<string, object?>(d, StringComparer.Ordinal))).ToList();
        }
        if (value is IReadOnlyList<string> strList)
        {
            return strList.ToList();
        }
        if (value is IReadOnlyList<FormFileValue> fileList)
        {
            return fileList.ToList();
        }
        return value;
    }

    internal static bool ValuesEqual(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a is IReadOnlyList<string> la && b is IReadOnlyList<string> lb)
        {
            return la.SequenceEqual(lb, StringComparer.Ordinal);
        }
        if (a is IReadOnlyList<FormFileValue> fa && b is IReadOnlyList<FormFileValue> fb)
        {
            return fa.SequenceEqual(fb);
        }
        if (a is List<Dictionary<string, object?>> da && b is List<Dictionary<string, object?>> db)
        {
            if (da.Count != db.Count) return false;
            for (var i = 0; i < da.Count; i++)
            {
                if (da[i].Count != db[i].Count) return false;
                foreach (var (k, va) in da[i])
                {
                    if (!db[i].TryGetValue(k, out var vb) || !Equals(va, vb)) return false;
                }
            }
            return true;
        }
        return Equals(a, b);
    }
}

