namespace Klyroo.Form;

// The options that are loaded (OptionsAsync). They are kept for each set of values the loader reads, the fields of DependsOn and the cells of
// DependsOnColumns, so a country chosen again and ten rows with the same category load once.
internal sealed partial class FormEngine
{
    // How many sets of options a field keeps beside the ones on screen.
    private const int KeptOptionSets = 32;

    private readonly Dictionary<FieldNode, List<OptionSet>> _optionSets = [];
    private readonly Lock _optionGate = new();

    // The choices whose options are loading because a value they depend on changed: what they hold may not be offered any more.
    private readonly HashSet<NodeKey> _staleChoices = [];

    private sealed class OptionSet(object?[] dependencies)
    {
        public object?[] Dependencies { get; } = dependencies;
        public IReadOnlyList<FormOptionItem> Items { get; set; } = [];
        public Exception? Error { get; set; }
        public CancellationTokenSource? Running { get; set; }
        public Task Done { get; set; } = Task.CompletedTask;
    }

    internal bool IsLoadingOptions(FieldNode field, FormScope scope) => field.OptionsLoader is not null && OptionsOf(field, scope).Running is not null;

    internal Exception? OptionsError(FieldNode field, FormScope scope) => field.OptionsLoader is null ? null : OptionsOf(field, scope).Error;

    // The options for the values the field reads now. The first time they are asked for, their load starts.
    private OptionSet OptionsOf(FieldNode field, FormScope scope)
    {
        var target = new Target(field, null, scope.Cells);
        OptionSet set;
        lock (_optionGate)
        {
            if (!_optionSets.TryGetValue(field, out var sets)) _optionSets[field] = sets = [];
            if (sets.Find(s => DependenciesEqual(s.Dependencies, target)) is { } known) return known;
            set = new OptionSet(DependencyValues(target) ?? []);
            sets.Add(set);
        }
        if (!_disposed) Load(field, scope, set);
        ForgetOldOptions(field);
        return set;
    }

    private void Load(FieldNode field, FormScope scope, OptionSet set)
    {
        var source = new CancellationTokenSource();
        set.Running = source;
        set.Error = null;
        var load = LoadAsync(field, scope, set, source);
        if (!load.IsCompleted) set.Done = load;
    }

    // Raises Changed only for a load that took time: the options of one that answers at once are already there for whoever asked, often a component that renders.
    private async Task LoadAsync(FieldNode field, FormScope scope, OptionSet set, CancellationTokenSource source)
    {
        var immediate = true;
        try
        {
            var load = field.OptionsLoader!(scope, source.Token);
            immediate = load.IsCompleted;
            var items = await load;
            if (!source.IsCancellationRequested) set.Items = items;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            // Another value was chosen meanwhile, or the form is gone.
        }
        catch (Exception ex)
        {
            set.Error = ex;
        }
        finally
        {
            if (ReferenceEquals(set.Running, source)) set.Running = null;
            source.Dispose();
        }
        if (immediate || _disposed || source.IsCancellationRequested) return;
        ClearStaleChoices(field);
        Changed?.Invoke();
    }

    // Waits for the loads that run. True when none of them failed.
    private static async Task<bool> WaitAsync(IReadOnlyCollection<OptionSet> sets, CancellationToken cancellationToken)
    {
        if (sets.Count > 0) await Task.WhenAll(sets.Select(s => s.Done)).WaitAsync(cancellationToken);
        return sets.All(s => s.Error is null);
    }

    // Loads the options of a field again, for the values it depends on now. The others it kept are dropped. False when they could not be loaded.
    internal Task<bool> ReloadOptionsAsync(FieldNode field, FormScope scope, CancellationToken cancellationToken = default)
    {
        if (field.OptionsLoader is null) return Task.FromResult(true);
        var current = new Target(field, null, scope.Cells);
        OptionSet? kept = null;
        List<OptionSet> dropped = [];
        lock (_optionGate)
        {
            if (_optionSets.TryGetValue(field, out var sets))
            {
                kept = sets.Find(s => DependenciesEqual(s.Dependencies, current));
                dropped = sets.Where(s => !ReferenceEquals(s, kept)).ToList();
                sets.RemoveAll(dropped.Contains);
            }
        }
        // Outside the lock: cancelling runs what waits for the load, inline.
        foreach (var other in dropped) CancelRun(other.Running);
        if (kept is null) return WaitAsync([OptionsOf(field, scope)], cancellationToken);
        if (kept.Running is not null) return WaitAsync([kept], cancellationToken);
        // The options on screen stay until the new ones are there.
        Load(field, scope, kept);
        Changed?.Invoke();
        return WaitAsync([kept], cancellationToken);
    }

    // For a field, or for the columns of a list in every row.
    internal Task<bool> ReloadOptionsAsync(FieldNode field, CancellationToken cancellationToken)
    {
        if (!IsList(field)) return ReloadOptionsAsync(field, this, cancellationToken);
        var targets = OptionTargets(LoaderNodes.Where(n => ReferenceEquals(n.List, field)));
        List<OptionSet> dropped = [];
        lock (_optionGate)
        {
            foreach (var column in targets.Select(t => t.Node).Distinct())
            {
                if (_optionSets.Remove(column, out var sets)) dropped.AddRange(sets);
            }
        }
        foreach (var set in dropped) CancelRun(set.Running);
        var loads = targets.Select(t => OptionsOf(t.Node, ScopeOf(t))).Distinct().ToList();
        Changed?.Invoke();
        return WaitAsync(loads, cancellationToken);
    }

    // Waits for the options of one field. False when they could not be loaded.
    internal async Task<bool> LoadOptionsAsync(FieldNode field, FormScope scope, CancellationToken cancellationToken)
    {
        if (field.OptionsLoader is null) return true;
        var set = OptionsOf(field, scope);
        await set.Done.WaitAsync(cancellationToken);
        return set.Error is null;
    }

    // Loads the options of the fields on screen, and of those that depend on a choice that changed with them. Ends when nothing loads any more.
    // False when the options of one of them could not be loaded.
    internal async Task<bool> LoadOptionsAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var sets = OptionTargets(CurrentLoaderFields()).Select(t => OptionsOf(t.Node, ScopeOf(t))).Distinct().ToList();
            var loads = sets.Where(s => s.Running is not null).Select(s => s.Done).ToList();
            if (loads.Count == 0) return sets.TrueForAll(s => s.Error is null);
            await Task.WhenAll(loads).WaitAsync(cancellationToken);
        }
    }

    // The same for one field, or for the columns of one list.
    internal async Task LoadOptionsOfAsync(FieldNode field, CancellationToken cancellationToken)
    {
        var nodes = LoaderNodes.Where(n => ReferenceEquals(n.List ?? n.Node, field)).ToList();
        if (nodes.Count == 0) return;
        while (true)
        {
            var loads = OptionTargets(nodes).Select(t => OptionsOf(t.Node, ScopeOf(t))).Where(s => s.Running is not null).Select(s => s.Done).Distinct().ToList();
            if (loads.Count == 0) return;
            await Task.WhenAll(loads).WaitAsync(cancellationToken);
        }
    }

    private IReadOnlyList<(FieldNode Node, FieldNode? List)>? _loaderNodes;

    private IReadOnlyList<(FieldNode Node, FieldNode? List)> LoaderNodes => _loaderNodes ??=
        FieldsAndColumns(f => f.OptionsLoader is not null);

    private IEnumerable<(FieldNode Node, FieldNode? List)> CurrentLoaderFields()
    {
        if (LoaderNodes.Count == 0) return [];
        IReadOnlyList<FieldNode> shown = ActiveFields;
        if (CurrentStep is { } step)
        {
            var fields = new List<FieldNode>();
            CollectActive(step.Fields, fields);
            shown = fields;
        }
        return LoaderNodes.Where(n => shown.Contains(n.List ?? n.Node));
    }

    private List<Target> OptionTargets(IEnumerable<(FieldNode Node, FieldNode? List)> nodes) => nodes
        .SelectMany(n => n.List is { } list ? GetArrayItems(list.Key).Select(row => new Target(n.Node, list, row)) : [new Target(n.Node)])
        .Where(t => t.List is null || ShouldRenderField(t.Node, ScopeOf(t)))
        .ToList();

    // After a value changed: the choices that depend on it get the options for the new one, and lose what those do not offer.
    private void ReloadDependentOptions(NodeKey changed)
    {
        if (LoaderNodes.Count == 0) return;
        foreach (var node in LoaderNodes)
        {
            var (field, list) = node;
            var byColumn = list is not null && changed.Column is { } column && list.Key == changed.Field
                && field.DependsOnColumns is { } columns && columns.Contains(column, StringComparer.Ordinal);
            if (!byColumn && !DependsOnKey(field, changed.Field)) continue;
            foreach (var target in OptionTargets([node]))
            {
                if (byColumn && !ReferenceEquals(target.Row, changed.Row)) continue;
                // A choice nobody made needs no check, and its options are loaded when it is shown.
                if (IsEmptyValue(ValueOf(target))) continue;
                _staleChoices.Add(target.Key);
                OptionsOf(field, ScopeOf(target));
            }
            CancelUnusedLoads(node);
            ClearStaleChoices(field);
        }
    }

    // Empties the choices whose options arrived without what they hold. A text field with suggestions keeps its text: it takes any.
    private void ClearStaleChoices(FieldNode field)
    {
        if (_staleChoices.Count == 0) return;
        foreach (var target in OptionTargets(LoaderNodes.Where(n => ReferenceEquals(n.Node, field))))
        {
            if (!_staleChoices.Contains(target.Key)) continue;
            var set = OptionsOf(field, ScopeOf(target));
            if (set.Running is not null) continue;
            _staleChoices.Remove(target.Key);
            if (set.Error is not null || field.Kind == FormFieldKind.AutoComplete) continue;
            var offered = GetFieldOptions(field, ScopeOf(target)).Select(o => o.Value).ToHashSet(StringComparer.Ordinal);
            var value = ValueOf(target);
            object? kept;
            if (value is IReadOnlyList<string> many)
            {
                var left = many.Where(offered.Contains).ToList();
                if (left.Count == many.Count) continue;
                kept = left;
            }
            else
            {
                if (value?.ToString() is not { Length: > 0 } text || offered.Contains(text)) continue;
                kept = null;
            }
            if (target.List is { } list) SetArrayItemValue(list.Key, IndexOfRow(list.Key, target.Row!), field.Key, kept);
            else SetValue(field.Key, kept);
        }
    }

    // A submission waits for the options a changed value asked for: what the field holds may have to go.
    private bool HasUnsettledChoices => _staleChoices.Count > 0
        && OptionTargets(LoaderNodes).Any(t => _staleChoices.Contains(t.Key) && OptionsOf(t.Node, ScopeOf(t)).Running is not null);

    private async Task SettleChoicesAsync(CancellationToken cancellationToken)
    {
        while (_staleChoices.Count > 0)
        {
            var loads = OptionTargets(LoaderNodes).Where(t => _staleChoices.Contains(t.Key)).Select(t => OptionsOf(t.Node, ScopeOf(t))).Where(s => s.Running is not null).Select(s => s.Done).ToList();
            if (loads.Count == 0) return;
            await Task.WhenAll(loads).WaitAsync(cancellationToken);
        }
    }

    private void CancelUnusedLoads((FieldNode Node, FieldNode? List) node)
    {
        var targets = OptionTargets([node]);
        List<OptionSet> unused;
        lock (_optionGate)
        {
            if (!_optionSets.TryGetValue(node.Node, out var sets)) return;
            unused = sets.Where(s => s.Running is not null && !targets.Exists(t => DependenciesEqual(s.Dependencies, t))).ToList();
            sets.RemoveAll(unused.Contains);
        }
        foreach (var set in unused) CancelRun(set.Running);
    }

    private void ForgetOldOptions(FieldNode field)
    {
        lock (_optionGate)
        {
            if (_optionSets[field].Count <= KeptOptionSets) return;
        }
        var targets = OptionTargets(LoaderNodes.Where(n => ReferenceEquals(n.Node, field)));
        lock (_optionGate)
        {
            var sets = _optionSets[field];
            var old = sets.Where(s => s.Running is null && !targets.Exists(t => DependenciesEqual(s.Dependencies, t))).ToList();
            // The last one was just asked for, by a row that may not be in the list yet.
            foreach (var set in old.Where(s => !ReferenceEquals(s, sets[^1])).Take(sets.Count - KeptOptionSets)) sets.Remove(set);
        }
    }

    private void CancelOptionLoads()
    {
        List<CancellationTokenSource?> running;
        lock (_optionGate) running = [.. _optionSets.Values.SelectMany(s => s).Select(s => s.Running)];
        foreach (var source in running) CancelRun(source);
    }
}
