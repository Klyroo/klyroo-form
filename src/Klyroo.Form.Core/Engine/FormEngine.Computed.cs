namespace Klyroo.Form;

// The computed fields and cells: their value is worked out from the others after every change, before anything is validated or told, so a rule, a hook or a
// component never sees an old one.
internal sealed partial class FormEngine
{
    private IReadOnlyList<(FieldNode Node, FieldNode? List)>? _computedNodes;
    private bool _computing;

    private IReadOnlyList<(FieldNode Node, FieldNode? List)> ComputedNodes => _computedNodes ??=
        FieldsAndColumns(f => f.Compute is not null);

    private List<(FieldNode Node, FieldNode? List)> FieldsAndColumns(Func<FieldNode, bool> predicate)
    {
        var result = new List<(FieldNode Node, FieldNode? List)>();
        foreach (var field in AllFields)
        {
            if (IsList(field)) result.AddRange(Columns(field).Where(predicate).Select(c => (c, (FieldNode?)field)));
            else if (predicate(field)) result.Add((field, null));
        }
        return result;
    }

    // Writes the computed values that changed and returns what they belong to. A computed field may read another one, whatever their order, so this goes on
    // until nothing changes: a chain of n fields settles in n rounds, and what still changes after that reads itself.
    private List<Target> Recompute()
    {
        var changed = new List<Target>();
        if (_computing || ComputedNodes is not { Count: > 0 } nodes) return changed;
        _computing = true;
        try
        {
            for (var round = 0; round <= nodes.Count; round++)
            {
                var settled = true;
                foreach (var target in nodes.SelectMany(ComputedTargets))
                {
                    var value = target.Node.Compute!(ScopeOf(target));
                    if (ValuesEqual(ValueOf(target), value)) continue;
                    settled = false;
                    if (target.Row is { } row) row[target.Node.Key] = value;
                    else _state[target.Node.Key] = value;
                    if (!changed.Contains(target)) changed.Add(target);
                }
                if (settled) return changed;
            }
        }
        finally
        {
            _computing = false;
        }
        throw new InvalidOperationException(
            $"The computed fields {string.Join(", ", nodes.Select(n => $"'{n.Node.Key}'"))} never settle: one of them reads itself, directly or through another, or gives another value each time it is asked.");
    }

    private IEnumerable<Target> ComputedTargets((FieldNode Node, FieldNode? List) computed) => computed.List is { } list
        ? GetArrayItems(list.Key).Select(row => new Target(computed.Node, list, row)).ToList()
        : [new Target(computed.Node)];

    // What a change of a field does for the others, for the computed ones that changed with it.
    private void AfterComputed(List<Target> changed)
    {
        foreach (var target in changed)
        {
            var node = target.Node;
            var isTouched = target.Row is null ? _touchedPaths.Contains(node.Key) : _touchedCells.Contains(target.Key);
            if (isTouched && node.Trigger != FormValidationTrigger.Submit)
            {
                ValidateTarget(target);
                if (node.AsyncValidators is { Count: > 0 }) ScheduleAsyncValidation(target);
            }
            node.Watch?.Invoke(ValueOf(target), ScopeOf(target));
            if (target.List is { } list)
            {
                // A change hook may have removed the row.
                if (IndexOfRow(list.Key, target.Row!) < 0) continue;
                AfterListChanged(list, GetArrayItems(list.Key), target.Row, node.Key);
                ValueChanged?.Invoke(CellPath(list.Key, IndexOfRow(list.Key, target.Row!), node.Key));
            }
            else
            {
                RevalidateDependents(target.Key);
                ValueChanged?.Invoke(node.Key);
            }
            ReloadDependentOptions(target.Key);
        }
    }
}
