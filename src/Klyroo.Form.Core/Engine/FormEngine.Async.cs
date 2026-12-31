namespace Klyroo.Form;

internal sealed partial class FormEngine
{
    internal bool HasPendingValidation => _pendingValidations.Count > 0;

    internal bool IsValidating(string path) => _pendingValidations.ContainsKey(path);

    // Raised when the asynchronous rules of a field start on a value, with a task that ends when they do: with the exception a rule threw, or null when they
    // answered or were cancelled. Raised with no task when the field is left with no check of its value running (an edit to an empty value, a reset), so a
    // listener can drop what it showed for the last one. Raised on the thread of the change.
    internal event Action<string, Task<Exception?>?>? AsyncCheckChanged;

    internal async Task<bool> ValidateAsync(bool currentStepOnly = false, CancellationToken cancellationToken = default)
    {
        var valid = Validate(currentStepOnly);
        for (var attempt = 0; ; attempt++)
        {
            var work = FieldsNeedingAsyncValidation(currentStepOnly);
            if (work.Count == 0) return valid;
            // A value that changes while its rule runs leaves a result for the old value, which is not "no error". Check again, and if the
            // results keep going stale report failure rather than success for a value no rule has seen.
            if (attempt == 3) return false;
            await Task.WhenAll(work.Select(item => CheckNowAsync(item.Field, item.Value, cancellationToken)));
            valid = Validate(currentStepOnly);
        }
    }

    // Starts the rules of every field in effect that has no answer for its value, without their debounce, and does not wait for them: what a validation
    // that cannot wait (Validate of a Blazor edit context) does, so that their messages arrive when they end. A run that already checks the value is kept.
    internal void StartAsyncChecks()
    {
        var started = false;
        foreach (var (field, _) in FieldsNeedingAsyncValidation(currentStepOnly: false))
        {
            ScheduleAsyncValidation(field);
            if (_backgroundRuns.TryGetValue(field.Key, out var run))
            {
                run.SkipDebounce.TrySetResult();
                started = true;
            }
        }
        if (started) Changed?.Invoke();
    }

    private bool HasAsyncWork(bool currentStepOnly) => FieldsNeedingAsyncValidation(currentStepOnly).Count > 0;

    private List<(FieldNode Field, object? Value)> FieldsNeedingAsyncValidation(bool currentStepOnly)
    {
        var result = new List<(FieldNode, object?)>();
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
            if (field.AsyncValidators is not { Count: > 0 }) continue;
            var value = GetValue(field.Key);
            if (IsAsyncEligible(field, value) && CachedAsyncResult(field, value) is null)
            {
                result.Add((field, CloneValue(value)));
            }
        }
        return result;
    }

    // An asynchronous rule runs for a value that is not empty and that passes the synchronous checks.
    private bool IsAsyncEligible(FieldNode field, object? value) =>
        field.AsyncValidators is { Count: > 0 }
        && Schema.ValidateMode is FormValidationMode.All or FormValidationMode.ValidatorsOnly
        && !IsEmptyValue(value)
        && CheckValueSync(field, value) is null;

    // A result holds for the value it was computed for and for the values the rules read through DependsOn at that time: a username free in one domain
    // may be taken in another.
    private AsyncResult? CachedAsyncResult(FieldNode field, object? value) =>
        _asyncResults.TryGetValue(field.Key, out var result) && ValuesEqual(result.Value, value) && DependenciesEqual(result.Dependencies, field)
            ? result : null;

    private string? CachedAsyncError(FieldNode field, object? value) =>
        field.AsyncValidators is { Count: > 0 } ? CachedAsyncResult(field, value)?.Message : null;

    // The values of the fields the field depends on, in the order of DependsOn, or null when it depends on none.
    private object?[]? DependencyValues(FieldNode field) =>
        field.DependsOn is { Count: > 0 } keys ? keys.Select(k => CloneValue(GetValue(k))).ToArray() : null;

    private bool DependenciesEqual(object?[]? seen, FieldNode field)
    {
        if (field.DependsOn is not { Count: > 0 } keys) return true;
        if (seen is null || seen.Length != keys.Count) return false;
        for (var i = 0; i < keys.Count; i++)
        {
            if (!ValuesEqual(seen[i], GetValue(keys[i]))) return false;
        }
        return true;
    }

    private sealed class AsyncResult(object? value, object?[]? dependencies, string? message)
    {
        public object? Value { get; } = value;
        public object?[]? Dependencies { get; } = dependencies;
        public string? Message { get; } = message;
    }

    private static async ValueTask<string?> RunRulesAsync(FieldNode field, FormEngine form, object? value, CancellationToken cancellationToken)
    {
        foreach (var rule in field.AsyncValidators ?? [])
        {
            var message = await rule.Validate(value, form, cancellationToken);
            if (!string.IsNullOrEmpty(message)) return message;
        }
        return null;
    }

    private void StoreAsyncResult(FieldNode field, object? value, object?[]? dependencies, string? message)
    {
        _asyncResults[field.Key] = new AsyncResult(value, dependencies, message);
        if (ActiveFields.Contains(field)) ValidateFieldCore(field);
    }

    // Submission needs the result for this value: take it from the background run that has it (cutting its debounce short, so the service is not called
    // twice for one value and submission does not wait for the debounce), otherwise run the rules now.
    private async Task CheckNowAsync(FieldNode field, object? value, CancellationToken cancellationToken)
    {
        if (_backgroundRuns.TryGetValue(field.Key, out var background) && ValuesEqual(background.Value, value)
            && DependenciesEqual(background.Dependencies, field))
        {
            background.SkipDebounce.TrySetResult();
            await background.Done.WaitAsync(cancellationToken);
            if (CachedAsyncResult(field, value) is not null) return;
        }
        await RunNowAsync(field, value, cancellationToken);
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
    private async Task RunNowAsync(FieldNode field, object? value, CancellationToken cancellationToken)
    {
        CancelPendingValidation(field.Key);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pendingValidations[field.Key] = cts;
        TaskCompletionSource<Exception?>? outcome = null;
        if (AsyncCheckChanged is { } listener)
        {
            outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
            listener(field.Key, outcome.Task);
        }
        Changed?.Invoke();
        var dependencies = DependencyValues(field);
        try
        {
            var message = await RunRulesAsync(field, this, value, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            StoreAsyncResult(field, value, dependencies, message);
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
            _pendingValidations.TryRemove(new KeyValuePair<string, CancellationTokenSource>(field.Key, cts));
            Changed?.Invoke();
        }
    }

    // Starts the debounced background run for the current value, cancelling an older one. Does nothing when there is nothing to check, or when the run in
    // progress already checks this value (leaving a field after typing in it must not call the service a second time for the same text).
    // The new run is registered before the old one is cancelled: cancelling runs the continuations of whoever awaited the old run, inline, and one of
    // them (ValidateAsync) must find the new run and wait for it instead of starting a second run for the same value.
    private void ScheduleAsyncValidation(FieldNode field)
    {
        if (!_disposed && _backgroundRuns.TryGetValue(field.Key, out var running)
            && _pendingValidations.TryGetValue(field.Key, out var pending) && ReferenceEquals(pending, running.Cts)
            && ValuesEqual(running.Value, GetValue(field.Key)) && DependenciesEqual(running.Dependencies, field))
        {
            return;
        }
        _pendingValidations.TryRemove(field.Key, out var previous);
        CancellationTokenSource? cts = null;
        BackgroundRun? run = null;
        object? value = null;
        if (!_disposed)
        {
            value = CloneValue(GetValue(field.Key));
            if (ActiveFields.Contains(field) && IsAsyncEligible(field, value) && CachedAsyncResult(field, value) is null)
            {
                cts = new CancellationTokenSource();
                run = new BackgroundRun(value, DependencyValues(field), cts);
                _pendingValidations[field.Key] = cts;
                _backgroundRuns[field.Key] = run;
            }
        }
        CancelRun(previous);
        if (cts is not null && run is not null)
        {
            _ = RunInBackgroundAsync(field, value, cts, run);
            AsyncCheckChanged?.Invoke(field.Key, run.Outcome.Task);
        }
        else
        {
            AsyncCheckChanged?.Invoke(field.Key, null);
        }
    }

    private async Task RunInBackgroundAsync(FieldNode field, object? value, CancellationTokenSource cts, BackgroundRun run)
    {
        var finished = false;
        try
        {
            var debounce = field.AsyncValidators!.Max(r => r.Debounce);
            if (debounce > TimeSpan.Zero)
            {
                using var delay = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                await Task.WhenAny(Task.Delay(debounce, delay.Token), run.SkipDebounce.Task);
                await delay.CancelAsync();
                cts.Token.ThrowIfCancellationRequested();
            }
            var message = await RunRulesAsync(field, this, value, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            StoreAsyncResult(field, value, run.Dependencies, message);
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
            var current = _pendingValidations.TryRemove(new KeyValuePair<string, CancellationTokenSource>(field.Key, cts));
            _backgroundRuns.TryRemove(new KeyValuePair<string, BackgroundRun>(field.Key, run));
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

    private void CancelPendingValidation(string key)
    {
        if (_pendingValidations.TryRemove(key, out var cts))
        {
            CancelRun(cts);
        }
        AsyncCheckChanged?.Invoke(key, null);
    }

    private bool _disposed;

    internal void CancelPendingValidations() => CancelAllPendingValidations();

    public void Dispose()
    {
        _disposed = true;
        CancelAllPendingValidations();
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
    }
}
