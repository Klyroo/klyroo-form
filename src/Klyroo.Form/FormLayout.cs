namespace Klyroo.Form;

// Grid helpers shared by the components: the Columns of the schema set the column count and every span is clamped to it.
internal static class FormLayout
{
    public static int Columns(FormDefinition schema) => Math.Clamp(schema.Columns, 1, 12);

    public static string GridStyle(int columns) => $"grid-template-columns: repeat({columns}, minmax(0, 1fr))";

    public static string SpanStyle(int span, int columns)
    {
        var s = Math.Clamp(span, 1, columns);
        return $"grid-column: span {s} / span {s}";
    }

    // Ids are built from the id prefix of the form (unique per form instance) and the field key; anything in the key that is not a letter, digit, dash or underscore becomes a dash.
    public static string Id(FormEngine form, string key)
    {
        Span<char> buffer = key.Length <= 128 ? stackalloc char[key.Length] : new char[key.Length];
        for (var i = 0; i < key.Length; i++)
        {
            var c = key[i];
            buffer[i] = char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-';
        }
        return form.IdPrefix + new string(buffer);
    }

    // The id of the error summary of a form.
    public static string SummaryId(FormEngine form) => Id(form, "summary-" + form.Schema.FormKey);

    // The id of the control to focus for an error: the field, the cell of a list, or the summary when the error belongs to the form.
    public static string TargetId(FormEngine form, FormErrorEntry entry) =>
        entry.FieldKey is null ? SummaryId(form)
        : entry.RowIndex is { } row && entry.ChildKey is { } child ? Id(form, $"{entry.FieldKey}-{row}-{child}")
        : Id(form, entry.FieldKey);

    // The id to focus after a failed submit or Next: the first field in error, else the summary, else nothing. A field in a tab that is not selected is not
    // rendered, so its tab is selected first.
    public static string? FirstErrorTargetId(FormEngine form)
    {
        var entries = form.GetErrorEntries();
        if (entries.Count == 0) return null;
        Reveal(form, entries[0]);
        return TargetId(form, entries[0]);
    }

    // Selects the tabs that hold the field of an error, so the next render draws its control. True when a selection changed.
    public static bool Reveal(FormEngine form, FormErrorEntry entry)
    {
        if (entry.FieldKey is not { } key) return false;
        var roots = form.CurrentStep?.Fields
            ?? (form.Schema.Sections.Count > 0 ? form.Schema.Sections.SelectMany(s => s.Fields) : form.Schema.Fields);
        var path = new List<(FieldNode Tabs, TabNode Tab)>();
        if (!FindTabs(roots, key, path)) return false;
        var tabs = FormUiState.For(form).ActiveTabs;
        var changed = false;
        foreach (var (field, tab) in path)
        {
            if (tabs.TryGetValue(field.Key, out var active) && active == tab.Key) continue;
            tabs[field.Key] = tab.Key;
            changed = true;
        }
        return changed;
    }

    // The tabs on the way to the field with this key, outermost first: true when the field was found.
    private static bool FindTabs(IEnumerable<FieldNode> fields, string key, List<(FieldNode Tabs, TabNode Tab)> path)
    {
        foreach (var field in fields)
        {
            if (field.Key == key && !FormEngine.IsContainer(field.Kind)) return true;
            if (field.Kind == FormFieldKind.Tabs)
            {
                foreach (var tab in field.Tabs ?? [])
                {
                    path.Add((field, tab));
                    if (FindTabs(tab.Fields, key, path)) return true;
                    path.RemoveAt(path.Count - 1);
                }
            }
            else if (FormEngine.IsContainer(field.Kind) && FindTabs(field.Fields ?? [], key, path))
            {
                return true;
            }
        }
        return false;
    }
}
