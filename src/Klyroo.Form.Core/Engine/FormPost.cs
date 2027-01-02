using System.Globalization;

namespace Klyroo.Form;

// The names a form posted from static server rendering gives its inputs. Each family is one dictionary of the posted form, so ASP.NET Core binds it
// with [SupplyParameterFromForm]: a key inside the brackets may hold dots (a member path) but no bracket.
internal static class FormPostNames
{
    // kf[{key}]: the value of a field. Repeated for a multiple choice and a date range.
    public const string Values = "kf";

    // kf-rows[{list}][{row}][{column}]: a cell of a list, and kf-rows[{list}][{row}][$row] the row of the loaded list it edits ("" for a new row).
    public const string Rows = "kf-rows";

    // kf-files[{key}]: the files of a file field.
    public const string Files = "kf-files";

    // kf-form[{name}]: about the form itself: its name, the action of the button that posted it, the step and the open tabs.
    public const string Meta = "kf-form";

    public const string RowOrigin = "$row";
    public const string NameMeta = "name";
    public const string ActionMeta = "action";
    public const string StepMeta = "step";
    public const string TabMetaPrefix = "tab:";

    public static string Field(string key) => $"{Values}[{key}]";

    public static string Cell(string list, int row, string column) => $"{Rows}[{list}][{row.ToString(CultureInfo.InvariantCulture)}][{column}]";

    public static string File(string key) => $"{Files}[{key}]";

    public static string MetaField(string name) => $"{Meta}[{name}]";
}

// What a form posted: its values, the cells of its lists and the files, as the form binding of ASP.NET Core hands them over.
internal sealed class FormPostData
{
    public IReadOnlyDictionary<string, string[]> Values { get; init; } = new Dictionary<string, string[]>();

    public IReadOnlyDictionary<string, Dictionary<int, Dictionary<string, string[]>>> Rows { get; init; } =
        new Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>();

    public IReadOnlyDictionary<string, IReadOnlyList<FormFileValue>> Files { get; init; } = new Dictionary<string, IReadOnlyList<FormFileValue>>();
}

// Writes what a form posted into its engine, as the user typing would, without touching a field: errors show after the action that follows (a submit,
// Next) validates. A field the post does not name keeps its value. Text that is not a value of its field (a number, a date, an option) keeps the field from
// submitting with an "enter a valid value" error.
internal static class FormPostBinder
{
    public static async Task BindAsync(FormEngine engine, FormPostData data, CultureInfo culture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(culture);
        var fields = Bindable(engine.AllFields).ToList();
        // The options of a choice may depend on other values, so choices are read last.
        foreach (var field in fields.Where(f => !IsChoice(f))) await BindFieldAsync(engine, field, data, culture, cancellationToken);
        foreach (var field in fields.Where(IsChoice)) await BindFieldAsync(engine, field, data, culture, cancellationToken);
    }

    // The fields that hold a value of their own: a list as a whole, not its columns, and no container or display block.
    internal static IEnumerable<FieldNode> Bindable(IEnumerable<FieldNode> fields)
    {
        foreach (var field in fields)
        {
            if (field.Ignore || FormEngine.IsStateless(field.Kind) || FormEngine.IsContainer(field.Kind) || field.Kind == FormFieldKind.Tabs) continue;
            yield return field;
        }
    }

    private static bool IsChoice(FieldNode field) =>
        field.Kind is FormFieldKind.Radio or FormFieldKind.CheckboxGroup or FormFieldKind.Select or FormFieldKind.AutoComplete;

    private static async Task BindFieldAsync(FormEngine engine, FieldNode field, FormPostData data, CultureInfo culture, CancellationToken cancellationToken)
    {
        // A field disabled for good is never written by a post: the browser does not send it, and a post that does was not made by the form. A computed field
        // is worked out again here, whatever the page posted for it.
        if (field.Disabled || field.Compute is not null) return;
        var key = field.Key;
        if (field.Kind is FormFieldKind.ArrayList or FormFieldKind.ArrayTable)
        {
            await BindRowsAsync(engine, field, data, culture, cancellationToken);
            return;
        }
        if (field.Kind == FormFieldKind.File)
        {
            // A file input posts nothing when no file is chosen, and a file cannot be written back into a page: the field keeps what it holds.
            if (data.Files.TryGetValue(key, out var files) && files.Count > 0) Write(engine, key, field.Multiple ? files.ToList() : files[0]);
            return;
        }
        if (!data.Values.TryGetValue(key, out var posted)) return;
        // Without its options a posted choice can be neither checked nor trusted: the field keeps its value.
        if (!await engine.LoadOptionsAsync(field, engine, cancellationToken)) return;
        switch (Read(field, engine.GetFieldOptions(field), posted, culture, out var control))
        {
            case ReadResult.Value:
                Write(engine, key, control);
                break;
            case ReadResult.InvalidText:
                Write(engine, key, control);
                engine.SetError(key, engine.Messages.InvalidValue, blocking: true);
                break;
            case ReadResult.Invalid:
                engine.SetError(key, engine.Messages.InvalidValue, blocking: true);
                break;
        }
    }

    // Writes only a change: a post repeats every value of the form, and a write runs the watchers and the rules of the field.
    private static void Write(FormEngine engine, string key, object? value)
    {
        var current = engine.GetValue(key);
        if (FormEngine.ValuesEqual(current, value) || (FormEngine.IsEmptyValue(current) && FormEngine.IsEmptyValue(value))) return;
        engine.SetValue(key, value);
    }

    private static async Task BindRowsAsync(FormEngine engine, FieldNode field, FormPostData data, CultureInfo culture, CancellationToken cancellationToken)
    {
        var key = field.Key;
        // A list always posts kf[{list}], so a list whose last row was removed still says it is empty.
        if (!data.Rows.TryGetValue(key, out var posted))
        {
            if (!data.Values.ContainsKey(key)) return;
            posted = [];
        }
        var loaded = engine.GetInitialValue(key) as IReadOnlyList<Dictionary<string, object?>> ?? [];
        var used = new HashSet<int>();
        var rows = new List<Dictionary<string, object?>>();
        var invalid = new List<(int Row, string Column)>();
        foreach (var (_, cells) in posted.OrderBy(p => p.Key))
        {
            // A row that was loaded starts from its loaded cells, and keeps the item it was read from, so the members of the item the form does not edit survive.
            var row = cells.TryGetValue(FormPostNames.RowOrigin, out var origin)
                && int.TryParse(origin.LastOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var from)
                && from < loaded.Count && used.Add(from)
                ? RowOrigin.Carry(loaded[from], new Dictionary<string, object?>(loaded[from], StringComparer.Ordinal))
                : engine.NewArrayRow(field);
            // As for the fields, the options of a choice may depend on the other cells of the row, so choices are read last.
            var scope = new FormScope(engine, key, row);
            foreach (var child in Bindable(field.Fields ?? []).OrderBy(IsChoice))
            {
                if (child.Disabled || child.Compute is not null || child.Kind is FormFieldKind.File or FormFieldKind.ArrayList or FormFieldKind.ArrayTable
                    || !cells.TryGetValue(child.Key, out var values))
                {
                    continue;
                }
                if (!await engine.LoadOptionsAsync(child, scope, cancellationToken)) continue;
                switch (Read(child, engine.GetFieldOptions(child, scope), values, culture, out var control))
                {
                    case ReadResult.Value:
                        row[child.Key] = control;
                        break;
                    case ReadResult.InvalidText:
                        row[child.Key] = control;
                        invalid.Add((rows.Count, child.Key));
                        break;
                    case ReadResult.Invalid:
                        invalid.Add((rows.Count, child.Key));
                        break;
                }
            }
            rows.Add(row);
        }
        if (!FormEngine.ValuesEqual(engine.GetValue(key), rows)) engine.SetValue(key, rows);
        foreach (var (row, column) in invalid) engine.SetError(FormEngine.CellPath(key, row, column), engine.Messages.InvalidValue, blocking: true);
    }

    internal enum ReadResult
    {
        // The text is a value of the field: control holds it.
        Value,
        // The text is no value of the field: control holds the text, so the input shows it again.
        InvalidText,
        // The text is no value of the field, and the field keeps its value (an option that does not exist).
        Invalid,
    }

    // Reads the posted texts of one input as the control value the built-in control of the kind would hold.
    internal static ReadResult Read(FieldNode field, IReadOnlyList<FormOptionItem> options, IReadOnlyList<string> posted, CultureInfo culture, out object? control)
    {
        control = null;
        var last = posted.Count == 0 ? "" : posted[^1] ?? "";
        switch (field.Kind)
        {
            case FormFieldKind.Checkbox:
            case FormFieldKind.Switch:
                // The hidden "false" before the checkbox makes an unchecked box post, so a missing value is not a missing field.
                control = posted.Contains("true", StringComparer.OrdinalIgnoreCase);
                return ReadResult.Value;

            case FormFieldKind.Number:
            case FormFieldKind.Slider:
                if (string.IsNullOrWhiteSpace(last)) return ReadResult.Value;
                if (TryReadNumber(last, culture, out control)) return ReadResult.Value;
                control = last;
                return ReadResult.InvalidText;

            case FormFieldKind.Rating:
                if (string.IsNullOrWhiteSpace(last)) return ReadResult.Value;
                var stars = Math.Max(1, (int)Math.Round(field.Max ?? 5));
                if (int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var star) && star >= 1 && star <= stars)
                {
                    control = star;
                    return ReadResult.Value;
                }
                return ReadResult.Invalid;

            case FormFieldKind.Date:
                return ReadTemporal(last, culture, TryDate, out control);

            case FormFieldKind.DateTime:
                return ReadTemporal(last, culture, TryDateTime, out control);

            case FormFieldKind.Time:
                return ReadTemporal(last, culture, TryTime, out control);

            case FormFieldKind.DateRange:
                var start = posted.Count > 0 ? posted[0] ?? "" : "";
                var end = posted.Count > 1 ? posted[1] ?? "" : "";
                var startRead = ReadTemporal(start, culture, TryDate, out var startValue);
                var endRead = ReadTemporal(end, culture, TryDate, out var endValue);
                var startText = startValue as string ?? "";
                var endText = endValue as string ?? "";
                control = startText.Length == 0 && endText.Length == 0 ? null : new List<string> { startText, endText };
                return startRead == ReadResult.Value && endRead == ReadResult.Value ? ReadResult.Value : ReadResult.InvalidText;

            case FormFieldKind.Radio:
            case FormFieldKind.Select when !field.Multiple:
                if (last.Length == 0) return ReadResult.Value;
                if (!IsOption(options, last)) return ReadResult.Invalid;
                control = last;
                return ReadResult.Value;

            case FormFieldKind.AutoComplete when !field.Multiple:
                control = ResolveAutoComplete(options, last);
                return ReadResult.Value;

            case FormFieldKind.CheckboxGroup:
            case FormFieldKind.Select:
            case FormFieldKind.AutoComplete:
                var picked = posted.Where(v => !string.IsNullOrEmpty(v)).Distinct(StringComparer.Ordinal).ToList();
                if (picked.Any(v => !IsOption(options, v))) return ReadResult.Invalid;
                control = picked;
                return ReadResult.Value;

            case FormFieldKind.Tag:
                // Without script the tags are one text input, comma separated.
                var tags = new List<string>();
                foreach (var part in posted.SelectMany(p => (p ?? "").Split(',')))
                {
                    var tag = part.Trim();
                    if (tag.Length > 0 && !tags.Contains(tag, StringComparer.Ordinal)) tags.Add(tag);
                }
                control = tags;
                return ReadResult.Value;

            default:
                // Text, Textarea, Password, PhoneNumber, ColorPicker, OneTimeCode, Hidden and Custom: the text itself, as the input gives it.
                control = last;
                return ReadResult.Value;
        }
    }

    private static bool IsOption(IReadOnlyList<FormOptionItem> options, string value) =>
        options.Any(o => !o.Disabled && string.Equals(o.Value, value, StringComparison.Ordinal));

    // The value of the option whose label matches the text (ignoring case) or whose value equals it, else the text: what the AutoComplete control does.
    internal static string? ResolveAutoComplete(IReadOnlyList<FormOptionItem> options, string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var match = options.FirstOrDefault(o => !o.Disabled && string.Equals(o.Label, text, StringComparison.OrdinalIgnoreCase))
            ?? options.FirstOrDefault(o => !o.Disabled && string.Equals(o.Value, text, StringComparison.Ordinal));
        return match?.Value ?? text;
    }

    private delegate bool TemporalReader(string text, CultureInfo culture, out string iso);

    private static ReadResult ReadTemporal(string text, CultureInfo culture, TemporalReader reader, out object? control)
    {
        control = null;
        if (string.IsNullOrWhiteSpace(text)) return ReadResult.Value;
        if (reader(text.Trim(), culture, out var iso))
        {
            control = iso;
            return ReadResult.Value;
        }
        control = text;
        return ReadResult.InvalidText;
    }

    // yyyy-MM-dd, what a date input posts; else a date written in the culture of the request (31/12/2026 in French).
    private static bool TryDate(string text, CultureInfo culture, out string iso)
    {
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || DateOnly.TryParse(text, culture, DateTimeStyles.None, out date))
        {
            iso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }
        iso = "";
        return false;
    }

    private static readonly string[] IsoDateTimes = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF"];

    private static bool TryDateTime(string text, CultureInfo culture, out string iso)
    {
        if (DateTime.TryParseExact(text, IsoDateTimes, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            || DateTime.TryParse(text, culture, DateTimeStyles.None, out value))
        {
            iso = value.ToString(value.Second == 0 && value.Millisecond == 0 ? "yyyy-MM-ddTHH:mm" : "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            return true;
        }
        iso = "";
        return false;
    }

    private static readonly string[] IsoTimes = ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];

    private static bool TryTime(string text, CultureInfo culture, out string iso)
    {
        if (TimeOnly.TryParseExact(text, IsoTimes, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            || TimeOnly.TryParse(text, culture, DateTimeStyles.None, out value))
        {
            iso = value.ToString(value.Second == 0 && value.Millisecond == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture);
            return true;
        }
        iso = "";
        return false;
    }

    // A number input posts the invariant form (1234.5), which is read first. Text in the culture of the request comes next (1 234,5 in French), with its
    // group separators only where they belong: "1,5" in English is no number, it is never 15.
    internal static bool TryReadNumber(string text, CultureInfo culture, out object? number)
    {
        number = FormValueConverter.NumberFromInput(text);
        if (number is not null) return true;
        var format = culture.NumberFormat;
        var trimmed = text.Trim();
        var group = format.NumberGroupSeparator;
        // French and others group with a (narrow) no-break space, which people type as a plain space.
        if (group.Length > 0 && char.IsWhiteSpace(group[0]))
        {
            trimmed = trimmed.Replace(' ', group[0]).Replace('\u00A0', group[0]).Replace('\u202F', group[0]);
        }
        if (!HasValidGroups(trimmed, format)) return false;
        if (!decimal.TryParse(trimmed, NumberStyles.Number, culture, out var value)) return false;
        number = FormValueConverter.NumberToControl(value);
        return number is not null;
    }

    private static bool HasValidGroups(string text, NumberFormatInfo format)
    {
        var group = format.NumberGroupSeparator;
        if (group.Length == 0 || !text.Contains(group, StringComparison.Ordinal)) return true;
        var decimalAt = text.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        var whole = decimalAt < 0 ? text : text[..decimalAt];
        if (decimalAt >= 0 && text[decimalAt..].Contains(group, StringComparison.Ordinal)) return false;
        whole = whole.TrimStart('-', '+', format.NegativeSign.FirstOrDefault('-'), format.PositiveSign.FirstOrDefault('+'));
        var parts = whole.Split(group);
        if (parts[0].Length is < 1 or > 3) return false;
        for (var i = 1; i < parts.Length; i++)
        {
            if (parts[i].Length != 3) return false;
        }
        return true;
    }
}
