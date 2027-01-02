namespace Klyroo.Form;

internal sealed partial class FormEngine
{
    internal bool HasPendingValidation => !_pendingValidations.IsEmpty;

    // For the key of a field, or the path of a cell (lines[0].sku).
    internal bool IsValidating(string path)
    {
        if (_pendingValidations.IsEmpty) return false;
        if (_pendingValidations.ContainsKey(new NodeKey(path))) return true;
        return TryParseCellPath(path, out var list, out var index, out var column) && TryGetRow(list, index, out var row)
            && _pendingValidations.ContainsKey(new NodeKey(list, row, column));
    }

    internal bool IsCellValidating(string arrayKey, Dictionary<string, object?> row, string childKey) =>
        !_pendingValidations.IsEmpty && _pendingValidations.ContainsKey(new NodeKey(arrayKey, row, childKey));

    // Raised with the key of a field or the path of a cell when its asynchronous rules start on a value, with a task that ends when they do: with the exception a rule threw, or null when they
    // answered or were cancelled. Raised with no task when the field is left with no check of its value running (an edit to an empty value, a reset), so a
    // listener can drop what it showed for the last one. When the rows of a list change places, the checks of the cells that moved are raised again under
    // their new path. Raised on the thread of the change.
    internal event Action<string, Task<Exception?>?>? AsyncCheckChanged;

    internal async Task<bool> ValidateAsync(bool currentStepOnly = false, CancellationToken cancellationToken = default)
    {
        await SettleChoicesAsync(cancellationToken);
        var valid = Validate(currentStepOnly);
        for (var attempt = 0; ; attempt++)
        {
            var work = FieldsNeedingAsyncValidation(currentStepOnly);
            if (work.Count == 0) return valid;
            // A value that changes while its rule runs leaves a result for the old value, which is not "no error". Check again, and if the
            // results keep going stale report failure rather than success for a value no rule has seen.
            if (attempt == 3) return false;
            await Task.WhenAll(work.Select(item => CheckNowAsync(item.Target, item.Value, cancellationToken)));
            valid = Validate(currentStepOnly);
        }
    }

    // Starts the rules of every field in effect that has no answer for its value, without their debounce, and does not wait for them: what a validation
    // that cannot wait (Validate of a Blazor edit context) does, so that their messages arrive when they end. A run that already checks the value is kept.
    internal void StartAsyncChecks()
    {
        var started = false;
        foreach (var (target, _) in FieldsNeedingAsyncValidation(currentStepOnly: false))
        {
            ScheduleAsyncValidation(target);
            if (_backgroundRuns.TryGetValue(target.Key, out var run))
            {
                run.SkipDebounce.TrySetResult();
                started = true;
            }
        }
        if (started) Changed?.Invoke();
    }

    private bool HasAsyncWork(bool currentStepOnly) => HasUnsettledChoices || FieldsNeedingAsyncValidation(currentStepOnly).Count > 0;

    private List<(Target Target, object? Value)> FieldsNeedingAsyncValidation(bool currentStepOnly)
    {
        var result = new List<(Target, object?)>();
        if (Schema.ValidateMode is not (FormValidationMode.All or FormValidationMode.ValidatorsOnly)) return result;
        IReadOnlyList<FieldNode> scope = ActiveFields;
        if (currentStepOnly && CurrentStep is not null)
        {
            var stepFields = new List<FieldNode>();
            CollectActive(CurrentStep.Fields, stepFields);
            scope = stepFields;
        }
        foreach (var field in scope)
        {
            AddIfNeeded(new Target(field));
            if (!IsList(field) || !Columns(field).Any(c => c.AsyncValidators is { Count: > 0 })) continue;
            foreach (var row in GetArrayItems(field.Key))
            {
                foreach (var cell in CellsOf(field, row)) AddIfNeeded(cell);
            }
        }
        return result;

        void AddIfNeeded(Target target)
        {
            if (target.Node.AsyncValidators is not { Count: > 0 }) return;
            var value = ValueOf(target);
            if (IsAsyncEligible(target, value) && CachedAsyncResult(target, value) is null) result.Add((target, CloneValue(value)));
        }
    }

    // An asynchronous rule runs for a value that is not empty and that passes the synchronous checks.
    private bool IsAsyncEligible(Target target, object? value) =>
        target.Node.AsyncValidators is { Count: > 0 }
        && Schema.ValidateMode is FormValidationMode.All or FormValidationMode.ValidatorsOnly
        && !IsEmptyValue(value)
        && CheckValueSync(target, value) is null;

    // A result holds for the value it was computed for and for the values the rules read through DependsOn and DependsOnColumns at that time: a username free in one domain
    // may be taken in another.
    private AsyncResult? CachedAsyncResult(Target target, object? value) =>
        _asyncResults.TryGetValue(target.Key, out var result) && ValuesEqual(result.Value, value) && DependenciesEqual(result.Dependencies, target)
            ? result : null;

    private string? CachedAsyncError(Target target, object? value) =>
        target.Node.AsyncValidators is { Count: > 0 } ? CachedAsyncResult(target, value)?.Message : null;

    // The values the rules read beside their own: the fields of DependsOn, then the cells of the row of DependsOnColumns. Null when there is none.
    private object?[]? DependencyValues(Target target)
    {
        var values = Dependencies(target).Select(CloneValue).ToArray();
        return values.Length == 0 ? null : values;
    }

    private IEnumerable<object?> Dependencies(Target target)
    {
        foreach (var key in target.Node.DependsOn ?? []) yield return GetValue(key);
        if (target.Row is null) yield break;
        foreach (var column in target.Node.DependsOnColumns ?? []) yield return target.Row.GetValueOrDefault(column);
    }

    private bool DependenciesEqual(object?[]? seen, Target target)
    {
        var index = 0;
        foreach (var value in Dependencies(target))
        {
            if (seen is null || index >= seen.Length || !ValuesEqual(seen[index++], value)) return false;
        }
        return true;
    }

    private sealed class AsyncResult(object? value, object?[]? dependencies, string? message)
    {
        public object? Value { get; } = value;
        public object?[]? Dependencies { get; } = dependencies;
        public string? Message { get; } = message;
    }

    private async ValueTask<string?> RunRulesAsync(Target target, object? value, CancellationToken cancellationToken)
    {
        foreach (var rule in target.Node.AsyncValidators ?? [])
        {
            var message = await rule.Validate(value, ScopeOf(target), cancellationToken);
            if (!string.IsNullOrEmpty(message)) return message;
        }
        return null;
    }

    private void StoreAsyncResult(Target target, object? value, object?[]? dependencies, string? message)
    {
        // The row left the list while the rule ran: nobody asks for its answer any more.
        if (target.Row is not null && IndexOfRow(target.List!.Key, target.Row) < 0) return;
        _asyncResults[target.Key] = new AsyncResult(value, dependencies, message);
        if (IsInEffect(target)) ValidateTargetCore(target);
    }

    // Submission needs the result for this value: take it from the background run that has it (cutting its debounce short, so the service is not called
    // twice for one value and submission does not wait for the debounce), otherwise run the rules now.
    private async Task CheckNowAsync(Target target, object? value, CancellationToken cancellationToken)
    {
        if (_backgroundRuns.TryGetValue(target.Key, out var background) && ValuesEqual(background.Value, value)
            && DependenciesEqual(background.Dependencies, target))
        {
            background.SkipDebounce.TrySetResult();
            await background.Done.WaitAsync(cancellationToken);
            if (CachedAsyncResult(target, value) is not null) return;
        }
        await RunNowAsync(target, value, cancellationToken);
    }

    private sealed class BackgroundRun(object? value, object?[]? dependencies, CancellationTokenSource cts)
    {
        public object? Value { get; } = value;
        public object?[]? Dependencies { get; } = dependencies;
        public CancellationTokenSource Cts { get; } = cts;
        public TaskCompletionSource SkipDebounce { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource DoneSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Done => DoneSource.Task;
        // What the run reports through AsyncCheckChanged: the exception a rule threw, else null.
        public TaskCompletionSource<Exception?> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // Runs the rules of a field now, for submission, and records the result for the value they saw.
    private async Task RunNowAsync(Target target, object? value, CancellationToken cancellationToken)
    {
        CancelPendingValidation(target.Key);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pendingValidations[target.Key] = cts;
        TaskCompletionSource<Exception?>? outcome = null;
        if (AsyncCheckChanged is not null)
        {
            outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
            AnnounceCheck(target.Key, outcome.Task);
        }
        Changed?.Invoke();
        var dependencies = DependencyValues(target);
        try
        {
            var message = await RunRulesAsync(target, value, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            StoreAsyncResult(target, value, dependencies, message);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // An edit or a reset replaced this run; ValidateAsync notices the missing result and runs the rule again. A cancellation the rule raised on its
            // own (the timeout of an HTTP client) is a failure of the rule and reaches the caller, like any other exception.
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // A rule failed: the listener is told, and the exception reaches the caller.
            outcome?.TrySetResult(ex);
            throw;
        }
        finally
        {
            outcome?.TrySetResult(null);
            // A replacement may already be validating the same field.
            _pendingValidations.TryRemove(new KeyValuePair<NodeKey, CancellationTokenSource>(target.Key, cts));
            Changed?.Invoke();
        }
    }

    // Starts the debounced background run for the current value, cancelling an older one. Does nothing when there is nothing to check, or when the run in
    // progress already checks this value (leaving a field after typing in it must not call the service a second time for the same text).
    // The new run is registered before the old one is cancelled: cancelling runs the continuations of whoever awaited the old run, inline, and one of
    // them (ValidateAsync) must find the new run and wait for it instead of starting a second run for the same value.
    private void ScheduleAsyncValidation(Target target)
    {
        if (!_disposed && _backgroundRuns.TryGetValue(target.Key, out var running)
            && _pendingValidations.TryGetValue(target.Key, out var pending) && ReferenceEquals(pending, running.Cts)
            && ValuesEqual(running.Value, ValueOf(target)) && DependenciesEqual(running.Dependencies, target))
        {
            return;
        }
        _pendingValidations.TryRemove(target.Key, out var previous);
        CancellationTokenSource? cts = null;
        BackgroundRun? run = null;
        object? value = null;
        if (!_disposed)
        {
            value = CloneValue(ValueOf(target));
            if (IsInEffect(target) && IsAsyncEligible(target, value) && CachedAsyncResult(target, value) is null)
            {
                cts = new CancellationTokenSource();
                run = new BackgroundRun(value, DependencyValues(target), cts);
                _pendingValidations[target.Key] = cts;
                _backgroundRuns[target.Key] = run;
            }
        }
        CancelRun(previous);
        if (cts is not null && run is not null)
        {
            _ = RunInBackgroundAsync(target, value, cts, run);
            AnnounceCheck(target.Key, run.Outcome.Task);
        }
        else
        {
            AnnounceCheck(target.Key, null);
        }
    }

    private async Task RunInBackgroundAsync(Target target, object? value, CancellationTokenSource cts, BackgroundRun run)
    {
        var finished = false;
        try
        {
            var debounce = target.Node.AsyncValidators!.Max(r => r.Debounce);
            if (debounce > TimeSpan.Zero)
            {
                using var delay = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                await Task.WhenAny(Task.Delay(debounce, delay.Token), run.SkipDebounce.Task);
                await delay.CancelAsync();
                cts.Token.ThrowIfCancellationRequested();
            }
            var message = await RunRulesAsync(target, value, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            StoreAsyncResult(target, value, run.Dependencies, message);
            finished = true;
        }
        catch (OperationCanceledException)
        {
            // A newer run or a reset replaced this one.
        }
        catch (Exception ex)
        {
            // The service is unreachable, say: the value stays unchecked, and submission runs the rule again and reports the failure to its caller.
            run.Outcome.TrySetResult(ex);
        }
        finally
        {
            run.Outcome.TrySetResult(null);
            var current = _pendingValidations.TryRemove(new KeyValuePair<NodeKey, CancellationTokenSource>(target.Key, cts));
            _backgroundRuns.TryRemove(new KeyValuePair<NodeKey, BackgroundRun>(target.Key, run));
            cts.Dispose();
            run.DoneSource.TrySetResult();
            if (current || finished) Changed?.Invoke();
        }
    }

    private static void CancelRun(CancellationTokenSource? source)
    {
        // The worker can finish and dispose its source after removal and before cancellation.
        try { source?.Cancel(); }
        catch (ObjectDisposedException) when (source is not null) { }
    }

    private void CancelPendingValidation(NodeKey key)
    {
        if (_pendingValidations.TryRemove(key, out var cts))
        {
            CancelRun(cts);
        }
        AnnounceCheck(key, null);
    }

    // Drops the checks and the results of the rows a list no longer has: a run in progress is cancelled, and its answer goes nowhere. The rows must have
    // left the list before, because cancelling runs the continuations of whoever awaits the run, inline.
    private void PruneCellChecks(string arrayKey)
    {
        if (_pendingValidations.IsEmpty && _asyncResults.IsEmpty) return;
        foreach (var key in _asyncResults.Keys.Where(IsGone).ToList()) _asyncResults.TryRemove(key, out _);
        foreach (var key in _pendingValidations.Keys.Where(IsGone).ToList()) CancelPendingValidation(key);

        bool IsGone(NodeKey key) => key.Field == arrayKey && key.Row is not null && IndexOfRow(arrayKey, key.Row) < 0;
    }

    // The last check of each cell a listener was told of, and the path it was told under: a path names a position, which changes under a running check.
    private readonly Dictionary<NodeKey, (string Path, Task<Exception?> Outcome)> _announcedChecks = [];

    private void AnnounceCheck(NodeKey key, Task<Exception?>? outcome)
    {
        if (AsyncCheckChanged is not { } listener) return;
        if (key.Row is null)
        {
            listener(key.Field, outcome);
            return;
        }
        if (IndexOfRow(key.Field, key.Row) is not (>= 0 and var index)) return;
        var path = CellPath(key.Field, index, key.Column!);
        lock (_announcedChecks)
        {
            if (outcome is null) _announcedChecks.Remove(key);
            else _announcedChecks[key] = (path, outcome);
        }
        listener(path, outcome);
    }

    // Before a row leaves its list: its path still names it.
    private void ForgetAnnouncedChecks(Dictionary<string, object?> row)
    {
        foreach (var key in AnnouncedChecks(k => ReferenceEquals(k.Row, row))) AnnounceCheck(key, null);
    }

    private List<NodeKey> AnnouncedChecks(Func<NodeKey, bool> which)
    {
        lock (_announcedChecks) return _announcedChecks.Keys.Where(which).ToList();
    }

    // After the rows of a list changed places: a listener is told that the old path of a moved cell has no check running, then of the check under the new one.
    private void ReannounceCellChecks(string arrayKey)
    {
        if (AsyncCheckChanged is not { } listener) return;
        var moved = new List<(string From, string To, Task<Exception?> Outcome)>();
        lock (_announcedChecks)
        {
            foreach (var (key, (path, outcome)) in _announcedChecks.Where(c => c.Key.Field == arrayKey).ToList())
            {
                var index = IndexOfRow(arrayKey, key.Row!);
                var current = index < 0 ? null : CellPath(arrayKey, index, key.Column!);
                if (current == path) continue;
                if (current is null)
                {
                    _announcedChecks.Remove(key);
                    continue;
                }
                _announcedChecks[key] = (current, outcome);
                moved.Add((path, current, outcome));
            }
        }
        foreach (var (from, _, _) in moved) listener(from, Task.FromResult<Exception?>(null));
        foreach (var (_, to, outcome) in moved) listener(to, outcome);
    }

    private bool _disposed;

    internal void CancelPendingValidations() => CancelAllPendingValidations();

    public void Dispose()
    {
        _disposed = true;
        CancelAllPendingValidations();
        CancelOptionLoads();
    }

    private void CancelAllPendingValidations()
    {
        foreach (var key in _pendingValidations.Keys.ToList()) CancelPendingValidation(key);
        if (AsyncCheckChanged is null) return;
        // The fields whose last check ended (and failed) are left with none too.
        foreach (var field in AllFields)
        {
            if (field.AsyncValidators is { Count: > 0 }) AsyncCheckChanged.Invoke(field.Key, null);
        }
        foreach (var cell in AnnouncedChecks(_ => true)) AnnounceCheck(cell, null);
    }
}
