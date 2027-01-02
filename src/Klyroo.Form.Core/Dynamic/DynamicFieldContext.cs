namespace Klyroo.Form.Dynamic;

/// <summary>
/// Where a condition, a rule, an options loader or a change handler of a <see cref="DynamicFieldSchema"/> runs: the form, and for a column of a repeatable list the row it runs on. A later version can add to it
/// without changing the delegates that take it.
/// </summary>
/// <remarks>A context belongs to the call that receives it. Its members read the form as it is now, also after an <c>await</c>.</remarks>
public sealed class DynamicFieldContext
{
    private readonly FormScope _scope;

    internal DynamicFieldContext(FormScope scope)
    {
        _scope = scope;
        Form = (DynamicFormController)scope.Owner!;
    }

    /// <summary>The form.</summary>
    public DynamicFormController Form { get; }

    /// <summary>The values of the row by column key, for a column of a repeatable list (<see cref="FormFieldKind.ArrayList"/>, <see cref="FormFieldKind.ArrayTable"/>). <c>null</c> for any other field.</summary>
    public IReadOnlyDictionary<string, object?>? Row => _scope.Cells;

    /// <summary>The zero-based position of the row in its list now: it follows the row when others are added, removed or moved. <c>-1</c> once the row was removed, and for a field that is not in a list.</summary>
    public int RowIndex => _scope.Cells is { } cells ? _scope.Engine.IndexOfRow(_scope.List!, cells) : -1;

    /// <summary>Reads a field of the form, like <see cref="DynamicFormController.GetValue(string)"/>.</summary>
    /// <param name="key">Key of the field.</param>
    /// <returns>The value, or <c>null</c> when the key has no value.</returns>
    public object? GetValue(string key) => Form.GetValue(key);

    /// <summary>Reads a field of the form converted to <typeparamref name="T"/>, like <see cref="DynamicFormController.GetValue{T}(string)"/>.</summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="key">Key of the field.</param>
    /// <returns>The converted value, or <c>default</c> when it is missing, blank or cannot be converted.</returns>
    public T? GetValue<T>(string key) => Form.GetValue<T>(key);

    /// <summary>Sets a field of the form, like <see cref="DynamicFormController.SetValue"/>. It is for <see cref="DynamicFieldSchema.OnChange"/>: a rule or a loader only reads.</summary>
    /// <param name="key">Key of the field.</param>
    /// <param name="value">The new value.</param>
    public void SetValue(string key, object? value) => Form.SetValue(key, value);

    /// <summary>Reads another cell of the same row, converted to <typeparamref name="T"/> as <see cref="GetValue{T}"/> does for a field. Name the column in <see cref="DynamicFieldSchema.DependsOnColumns"/>, so a change of it runs the rules and the loader of this one again.</summary>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="column">Key of the column.</param>
    /// <returns>The converted value, or <c>default</c> when it is missing, blank or cannot be converted.</returns>
    /// <exception cref="InvalidOperationException">The field is not a column of a repeatable list.</exception>
    public T? GetCell<T>(string column) =>
        Cells().TryGetValue(column, out var value) && FormValueConverter.TryConvert<T>(value, out var converted) ? converted : default;

    /// <summary>Sets another cell of the same row, like <see cref="DynamicFormController.SetArrayItemValue"/>. Does nothing once the row was removed.</summary>
    /// <param name="column">Key of the column.</param>
    /// <param name="value">The new value.</param>
    /// <exception cref="InvalidOperationException">The field is not a column of a repeatable list.</exception>
    public void SetCell(string column, object? value)
    {
        _ = Cells();
        if (RowIndex is >= 0 and var index) Form.SetArrayItemValue(_scope.List!, index, column, value);
    }

    private Dictionary<string, object?> Cells() =>
        _scope.Cells ?? throw new InvalidOperationException("This field is not a column of a repeatable list, so it has no row: read the form with GetValue.");
}
