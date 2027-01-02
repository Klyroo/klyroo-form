using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Klyroo.Form;

// The rows of the repeatable lists: a row is the dictionary of its cells, and that object is what identifies it. The state of a cell (its error, its touched
// flag, its asynchronous check) is keyed by the row object, so it follows the row when others are added, removed or moved. Only an error your code set by
// path (lines[0].sku) names a position, and is renamed when the positions change.
internal sealed partial class FormEngine
{
    // What a state belongs to: a field, or the cell of a column in a row. The equality of a row is the identity of the object.
    internal readonly record struct NodeKey(string Field, Dictionary<string, object?>? Row = null, string? Column = null);

    // A field, or the cell of a column in a row, with their definitions.
    internal readonly record struct Target(FieldNode Node, FieldNode? List = null, Dictionary<string, object?>? Row = null)
    {
        public NodeKey Key => List is null ? new NodeKey(Node.Key) : new NodeKey(List.Key, Row, Node.Key);
    }

    private FormScope ScopeOf(Target target) => target.List is null ? this : new FormScope(this, target.List.Key, target.Row);

    private object? ValueOf(Target target) => target.Row is null ? GetValue(target.Node.Key) : target.Row.GetValueOrDefault(target.Node.Key);

    internal bool IsInEffect(Target target) => target.List is null
        ? ActiveFields.Contains(target.Node)
        : IndexOfRow(target.List.Key, target.Row!) >= 0 && ActiveFields.Contains(target.List) && ShouldRenderField(target.Node, ScopeOf(target));

    internal static bool IsList(FieldNode field) => field.Kind is FormFieldKind.ArrayList or FormFieldKind.ArrayTable;

    // The children of a repeatable list that are columns: stateful leaves. Whether a cell is visible is asked for each row.
    internal static IEnumerable<FieldNode> Columns(FieldNode arrayField) =>
        (arrayField.Fields ?? []).Where(c => !c.Ignore && !IsStateless(c.Kind) && !IsContainer(c.Kind));

    // The cells of a row that are in effect now.
    private IEnumerable<Target> CellsOf(FieldNode arrayField, Dictionary<string, object?> row) =>
        Columns(arrayField).Select(c => new Target(c, arrayField, row)).Where(t => ShouldRenderField(t.Node, ScopeOf(t)));

    // The position of a row in its list, or -1 when it is not in it (any more).
    internal int IndexOfRow(string arrayKey, Dictionary<string, object?> row)
    {
        var rows = GetArrayItems(arrayKey);
        for (var i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i], row)) return i;
        }
        return -1;
    }

    // Which cells are in effect and at which path, for a read that asks it for many cells.
    private sealed class ActiveCells(FormEngine engine)
    {
        private readonly ILookup<string, FieldNode> _lists = engine.ActiveFields.Where(IsList).ToLookup(f => f.Key, StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<Dictionary<string, object?>, int>> _rows = new(StringComparer.Ordinal);

        public bool TryGetPath(NodeKey cell, [NotNullWhen(true)] out string? path)
        {
            path = null;
            if (!_rows.TryGetValue(cell.Field, out var rows))
            {
                rows = [];
                var items = engine.GetArrayItems(cell.Field);
                for (var i = 0; i < items.Count; i++) rows.TryAdd(items[i], i);
                _rows[cell.Field] = rows;
            }
            if (!rows.TryGetValue(cell.Row!, out var index)) return false;
            foreach (var list in _lists[cell.Field])
            {
                foreach (var column in Columns(list))
                {
                    if (column.Key != cell.Column || !engine.ShouldRenderField(column, new FormScope(engine, list.Key, cell.Row))) continue;
                    path = CellPath(cell.Field, index, column.Key);
                    return true;
                }
            }
            return false;
        }

        public bool Contains(NodeKey cell) => TryGetPath(cell, out _);
    }

    internal static string CellPath(string arrayKey, int index, string childKey) =>
        string.Create(CultureInfo.InvariantCulture, $"{arrayKey}[{index}].{childKey}");

    internal IReadOnlyList<Dictionary<string, object?>> GetArrayItems(string arrayKey)
    {
        if (_state.TryGetValue(arrayKey, out var val) && val is List<Dictionary<string, object?>> list)
        {
            return list;
        }
        return [];
    }

    private bool TryGetRow(string arrayKey, int index, [NotNullWhen(true)] out Dictionary<string, object?>? row)
    {
        var rows = GetArrayItems(arrayKey);
        row = index >= 0 && index < rows.Count ? rows[index] : null;
        return row is not null;
    }

    private Target? FindCell(string arrayKey, Dictionary<string, object?> row, string childKey) =>
        FindField(arrayKey) is { } list && list.Fields?.FirstOrDefault(f => f.Key == childKey) is { } child ? new Target(child, list, row) : null;

    internal void AddArrayItem(FieldNode arrayField)
    {
        ArgumentNullException.ThrowIfNull(arrayField);
        if (!_state.TryGetValue(arrayField.Key, out var val) || val is not List<Dictionary<string, object?>> list)
        {
            list = [];
            _state[arrayField.Key] = list;
        }
        list.Add(NewArrayRow(arrayField));
        var computed = Recompute();
        AfterListChanged(arrayField, list);
        ValueChanged?.Invoke(arrayField.Key);
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(arrayField.Key));
        Changed?.Invoke();
    }

    // A row as Add makes it: every column at its default.
    internal Dictionary<string, object?> NewArrayRow(FieldNode arrayField)
    {
        var item = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (arrayField.Fields is not null)
        {
            foreach (var child in arrayField.Fields)
            {
                item[child.Key] = child.DefaultFactory is not null ? child.DefaultFactory(this) : child.DefaultValue;
            }
        }
        return item;
    }

    internal void RemoveArrayItem(string arrayKey, int index)
    {
        if (!TryGetRow(arrayKey, index, out var row)) return;
        ForgetAnnouncedChecks(row);
        var list = (List<Dictionary<string, object?>>)_state[arrayKey]!;
        list.RemoveAt(index);
        foreach (var cell in _cellErrors.Keys.Where(c => ReferenceEquals(c.Row, row)).ToList()) _cellErrors.TryRemove(cell, out _);
        _touchedCells.RemoveWhere(c => ReferenceEquals(c.Row, row));
        RenameCustomCellErrors(arrayKey, i => i == index ? null : i > index ? i - 1 : i);
        AfterRowsMoved(arrayKey, list);
    }

    // Moves a row to another position. Its errors, its touched cells and its running checks go with it.
    internal void MoveArrayItem(string arrayKey, int from, int to)
    {
        if (from == to || !TryGetRow(arrayKey, from, out var row) || !TryGetRow(arrayKey, to, out _)) return;
        var list = (List<Dictionary<string, object?>>)_state[arrayKey]!;
        list.RemoveAt(from);
        list.Insert(to, row);
        RenameCustomCellErrors(arrayKey, i => i == from ? to : i > from && i <= to ? i - 1 : i < from && i >= to ? i + 1 : i);
        AfterRowsMoved(arrayKey, list);
    }

    private void AfterRowsMoved(string arrayKey, List<Dictionary<string, object?>> list)
    {
        PruneCellChecks(arrayKey);
        ReannounceCellChecks(arrayKey);
        var computed = Recompute();
        if (FindField(arrayKey) is { } arrayField) AfterListChanged(arrayField, list);
        ValueChanged?.Invoke(arrayKey);
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(arrayKey));
        Changed?.Invoke();
    }

    internal void SetArrayItemValue(string arrayKey, int index, string childKey, object? value, bool markTouched = false)
    {
        if (!TryGetRow(arrayKey, index, out var row)) return;
        // Nobody writes a computed cell, as for a field.
        if (FindCell(arrayKey, row, childKey) is { Node.Compute: not null } own)
        {
            if (markTouched) _touchedCells.Add(own.Key);
            AfterComputed(Recompute());
            Changed?.Invoke();
            return;
        }
        var changed = ValueChanged is not null && (!row.TryGetValue(childKey, out var before) || ValueDiffers(before, value));
        row[childKey] = value;
        var computed = Recompute();
        // An error your code set on the cell goes with the value it was about, like the error of a field on Set.
        _customErrors.Remove(CellPath(arrayKey, index, childKey));
        if (FindCell(arrayKey, row, childKey) is { List: { } arrayField, Node: var child } target)
        {
            if (markTouched || child.Trigger == FormValidationTrigger.Input)
            {
                _touchedCells.Add(target.Key);
            }
            if (child.Trigger == FormValidationTrigger.Submit)
            {
                _cellErrors.TryRemove(target.Key, out _);
            }
            else if (_touchedCells.Contains(target.Key))
            {
                ValidateTarget(target);
            }
            child.Watch?.Invoke(value, ScopeOf(target));
            AfterListChanged(arrayField, GetArrayItems(arrayKey), row, childKey);
            if (child.AsyncValidators is { Count: > 0 })
            {
                if (child.Trigger != FormValidationTrigger.Submit && _touchedCells.Contains(target.Key)) ScheduleAsyncValidation(target);
                else CancelPendingValidation(target.Key);
            }
        }
        // A change hook may have moved the row, or removed it.
        if (changed && IndexOfRow(arrayKey, row) is >= 0 and var current) ValueChanged?.Invoke(CellPath(arrayKey, current, childKey));
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(arrayKey, row, childKey));
        Changed?.Invoke();
    }

    internal void MarkArrayItemTouched(string arrayKey, int index, string childKey)
    {
        if (!TryGetRow(arrayKey, index, out var row) || FindCell(arrayKey, row, childKey) is not { } target) return;
        _touchedCells.Add(target.Key);
        if (target.Node.Trigger != FormValidationTrigger.Submit)
        {
            ValidateTarget(target);
            if (target.Node.AsyncValidators is { Count: > 0 }) ScheduleAsyncValidation(target);
        }
        Changed?.Invoke();
    }

    internal string? GetArrayItemError(string arrayKey, int index, string childKey)
    {
        // An error set on the cell path wins, as it does for a field.
        if (_customErrors.Count > 0 && _customErrors.TryGetValue(CellPath(arrayKey, index, childKey), out var custom)) return custom.Message;
        if (_cellErrors.IsEmpty || !TryGetRow(arrayKey, index, out var row)) return null;
        var cell = new NodeKey(arrayKey, row, childKey);
        return _touchedCells.Contains(cell) && _cellErrors.TryGetValue(cell, out var err) && new ActiveCells(this).Contains(cell) ? err : null;
    }

    // The row of the baseline a row was copied from, or null for a row added since.
    private Dictionary<string, object?>? BaselineRow(string arrayKey, Dictionary<string, object?> row) =>
        (GetInitialValue(arrayKey) as List<Dictionary<string, object?>>)?.Find(r => RowOrigin.IsSameRow(r, row));

    // A cell of a row added since the baseline has no value to go back to: it is not saved, whatever it holds.
    internal bool IsCellDirty(string arrayKey, Dictionary<string, object?> row, string childKey) =>
        !IsDirtyIgnored(arrayKey)
        && (BaselineRow(arrayKey, row) is not { } baseline || !ValuesEqual(row.GetValueOrDefault(childKey), baseline.GetValueOrDefault(childKey)));

    // Puts a cell back to its value in the baseline, or to the default of its column in a row added since.
    internal void ResetCell(FieldNode arrayField, Dictionary<string, object?> row, FieldNode child)
    {
        var index = IndexOfRow(arrayField.Key, row);
        if (index < 0) return;
        var value = BaselineRow(arrayField.Key, row) is { } baseline ? CloneValue(baseline.GetValueOrDefault(child.Key))
            : child.DefaultFactory is { } factory ? factory(this) : child.DefaultValue;
        var changed = !ValuesEqual(row.GetValueOrDefault(child.Key), value);
        row[child.Key] = value;
        var computed = Recompute();
        var target = new Target(child, arrayField, row);
        _customErrors.Remove(CellPath(arrayField.Key, index, child.Key));
        _cellErrors.TryRemove(target.Key, out _);
        _touchedCells.Remove(target.Key);
        CancelPendingValidation(target.Key);
        _asyncResults.TryRemove(target.Key, out _);
        if (changed)
        {
            child.Watch?.Invoke(value, ScopeOf(target));
            AfterListChanged(arrayField, GetArrayItems(arrayField.Key), row, child.Key);
        }
        AfterComputed(computed);
        ReloadDependentOptions(new NodeKey(arrayField.Key, row, child.Key));
        // A change hook may have moved the row, or removed it.
        if (IndexOfRow(arrayField.Key, row) is >= 0 and var current) ValuesReset?.Invoke(CellPath(arrayField.Key, current, child.Key));
        Changed?.Invoke();
    }

    private void ValidateArrayCells(FieldNode arrayField)
    {
        RemoveCellErrors(arrayField.Key);
        foreach (var row in GetArrayItems(arrayField.Key).ToList())
        {
            foreach (var target in CellsOf(arrayField, row).ToList())
            {
                _touchedCells.Add(target.Key);
                ValidateTargetCore(target);
            }
        }
    }

    // A change of the rows, or of one cell of a row.
    private void AfterListChanged(FieldNode arrayField, IReadOnlyList<Dictionary<string, object?>> list, Dictionary<string, object?>? row = null, string? column = null)
    {
        if (arrayField.Trigger == FormValidationTrigger.Submit)
        {
            _validationErrors.TryRemove(arrayField.Key, out _);
        }
        else if (_touchedPaths.Contains(arrayField.Key))
        {
            ValidateField(arrayField);
        }
        arrayField.Watch?.Invoke(list, this);
        RevalidateDependents(new NodeKey(arrayField.Key, row, column));
    }

    private void RemoveCellErrors(string arrayKey)
    {
        foreach (var cell in _cellErrors.Keys.Where(c => c.Field == arrayKey).ToList()) _cellErrors.TryRemove(cell, out _);
    }

    private void RemoveCellState(string arrayKey)
    {
        RemoveCellErrors(arrayKey);
        _touchedCells.RemoveWhere(c => c.Field == arrayKey);
        if (_customErrors.Count > 0) RenameCustomCellErrors(arrayKey, _ => null);
    }

    // Gives the errors your code set on the cells of a list the path of their row after a change of positions, or removes them (null).
    private void RenameCustomCellErrors(string arrayKey, Func<int, int?> position)
    {
        var errors = new List<(string Path, int Row, string Column, (string Message, bool Blocking) Error)>();
        foreach (var (path, error) in _customErrors)
        {
            if (path.Length > arrayKey.Length && path.StartsWith(arrayKey, StringComparison.Ordinal) && path[arrayKey.Length] == '['
                && TryParseCellPath(path, out var list, out var row, out var column) && list == arrayKey)
            {
                errors.Add((path, row, column, error));
            }
        }
        foreach (var (path, _, _, _) in errors) _customErrors.Remove(path);
        foreach (var (_, row, column, error) in errors)
        {
            if (position(row) is { } moved) _customErrors[CellPath(arrayKey, moved, column)] = error;
        }
    }
}
