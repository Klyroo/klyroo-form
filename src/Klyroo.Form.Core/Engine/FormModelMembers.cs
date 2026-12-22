using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Klyroo.Form;

// The members of the model behind the fields of a typed form, for code that names a field the way a Blazor FieldIdentifier does: by the object that holds its
// member and the name of the member (model.Address.City is the member City of the object model.Address). A dynamic schema has none.
internal interface IFormModelMembers
{
    Type ModelType { get; }

    // The properties from the model down to the member of a field, or null when the key is not a field bound to a member.
    IReadOnlyList<PropertyInfo>? MemberPath(string key);

    // The properties from an item of a repeatable list down to the member of one of its columns, or null.
    IReadOnlyList<PropertyInfo>? ColumnPath(string listKey, string columnKey);

    // The value the member of a field has in a model, as the control of the field stores it.
    bool TryReadControl(object model, string key, out object? control);

    // The value the member of a column has in an item of the list, as the control of the cell stores it.
    bool TryReadColumnControl(object item, string listKey, string columnKey, out object? control);
}

// The columns of a repeatable list, without the type of its items.
internal interface IListRows
{
    IReadOnlyList<PropertyInfo>? ColumnPath(string column);

    bool TryReadControl(object item, string column, out object? control);
}

// What a typed schema gives to IFormModelMembers: its bindings, and the columns of its lists.
internal sealed class ModelMembers<TModel>(IReadOnlyList<IFieldBinding<TModel>> bindings, IReadOnlyDictionary<string, IListRows> lists) : IFormModelMembers
{
    private readonly Dictionary<string, IFieldBinding<TModel>> _bindings = bindings
        .GroupBy(b => b.Key, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public Type ModelType => typeof(TModel);

    public IReadOnlyList<PropertyInfo>? MemberPath(string key) => _bindings.TryGetValue(key, out var binding) ? binding.Member.Path : null;

    public IReadOnlyList<PropertyInfo>? ColumnPath(string listKey, string columnKey) => lists.TryGetValue(listKey, out var rows) ? rows.ColumnPath(columnKey) : null;

    public bool TryReadControl(object model, string key, out object? control)
    {
        control = null;
        if (model is not TModel typed || !_bindings.TryGetValue(key, out var binding)) return false;
        control = binding.ReadControl(typed);
        return true;
    }

    public bool TryReadColumnControl(object item, string listKey, string columnKey, out object? control)
    {
        control = null;
        return lists.TryGetValue(listKey, out var rows) && rows.TryReadControl(item, columnKey, out control);
    }
}

internal sealed partial class FormEngine
{
    // The object that holds the member of a field, or of a cell of a repeatable list, in a model, and the name of that member: the pair
    // FieldIdentifier.Create(() => model.Lines[0].Sku) gives. False for a dynamic form, a model of another type, a key that is no member, a null object on the
    // way, and a row that was added in the form (it has no item yet).
    internal bool TryGetMemberOwner(object model, string path, [NotNullWhen(true)] out object? holder, [NotNullWhen(true)] out string? member)
    {
        holder = null;
        member = null;
        if (Schema.Members is not { } members || !members.ModelType.IsInstanceOfType(model)) return false;
        if (TryParseCellPath(path, out var list, out var row, out var column))
        {
            var rows = GetArrayItems(list);
            return row < rows.Count && RowOrigin.Get(rows[row]) is { } item && members.ColumnPath(list, column) is { Count: > 0 } cells
                && Walk(item, cells, out holder, out member);
        }
        return members.MemberPath(path) is { Count: > 0 } properties && Walk(model, properties, out holder, out member);
    }

    // The value the member behind a field or a cell has now in the model, as the control stores it. False when the path has no member there.
    internal bool TryReadModelControl(object model, string path, out object? control)
    {
        control = null;
        if (Schema.Members is not { } members) return false;
        if (TryParseCellPath(path, out var list, out var row, out var column))
        {
            var rows = GetArrayItems(list);
            return row < rows.Count && RowOrigin.Get(rows[row]) is { } item && members.TryReadColumnControl(item, list, column, out control);
        }
        return members.TryReadControl(model, path, out control);
    }

    private static bool Walk(object start, IReadOnlyList<PropertyInfo> path, [NotNullWhen(true)] out object? holder, [NotNullWhen(true)] out string? member)
    {
        object? current = start;
        for (var i = 0; i < path.Count - 1 && current is not null; i++)
        {
            current = path[i].GetValue(current);
        }
        holder = current;
        member = current is null ? null : path[^1].Name;
        return current is not null;
    }

    // Reads a cell path (lines[0].sku, see CellPath) into the key of its list, the row and the key of its column.
    internal static bool TryParseCellPath(string path, out string list, out int row, out string column)
    {
        list = "";
        column = "";
        row = -1;
        var open = path.IndexOf('[', StringComparison.Ordinal);
        if (open <= 0) return false;
        var close = path.IndexOf("].", open, StringComparison.Ordinal);
        if (close < 0 || close + 2 >= path.Length) return false;
        if (!int.TryParse(path.AsSpan(open + 1, close - open - 1), NumberStyles.None, CultureInfo.InvariantCulture, out row)) return false;
        list = path[..open];
        column = path[(close + 2)..];
        return true;
    }
}
