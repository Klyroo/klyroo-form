namespace Klyroo.Form;

// Where a condition, a rule or a change hook of a field runs: the form, and for a column of a repeatable list the row it runs on. A row is its object and
// never its position, so it stays the same row when others are added, removed or moved.
internal readonly record struct FormScope(FormEngine Engine, string? List = null, Dictionary<string, object?>? Cells = null)
{
    public static implicit operator FormScope(FormEngine engine) => new(engine);

    public object? Owner => Engine.Owner;

    // The typed controller a delegate of a typed schema receives.
    public FormController<TModel> Form<TModel>() => (FormController<TModel>)Engine.Owner!;

    // The value of another field of the form, or of another cell of the row.
    public object? Sibling(string key) => Cells is null ? Engine.GetValue(key) : Cells.GetValueOrDefault(key);

    // The row a delegate of a column receives.
    public FormRow<TItem> Row<TItem>() => new(Engine, List!, Cells!);
}
