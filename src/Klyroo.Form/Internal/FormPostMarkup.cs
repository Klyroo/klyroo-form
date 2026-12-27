using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace Klyroo.Form.Internal;

// The parts of a form that only exist when it posts from static server rendering: the hidden inputs that carry the values of the fields the page does not
// show (another step, a hidden section or field, a tab that is not open), so that a post brings the whole form back, and the reading of posted files.
internal static class FormPostMarkup
{
    // The hidden inputs of every field in these subtrees. A password, a one-time code and a file are never written into the page; a value the post cannot
    // read back as text (an object of a custom field) is left out, and the field then keeps the value it was loaded with.
    public static RenderFragment Carry(FormEngine form, IEnumerable<FieldNode> fields) => builder =>
    {
        foreach (var field in FormPostBinder.Bindable(Flatten(fields)))
        {
            WriteField(builder, form, field);
        }
    };

    // The hidden inputs of the columns of one row that have no control on screen.
    public static RenderFragment CarryCells(FormEngine form, FieldNode list, int row, IReadOnlyDictionary<string, object?> cells, IEnumerable<FieldNode> columns) => builder =>
    {
        foreach (var column in FormPostBinder.Bindable(columns))
        {
            if (!Carried(column)) continue;
            WriteValue(builder, FormPostNames.Cell(list.Key, row, column.Key), cells.GetValueOrDefault(column.Key));
        }
    };

    // The row of the loaded list a row edits, by the item it was read from ("" for a row added since): a post rebuilds the row on that item.
    public static string RowOrigin(FormEngine form, string listKey, IReadOnlyDictionary<string, object?> row)
    {
        if (Klyroo.Form.RowOrigin.Get(row) is not { } item) return "";
        if (form.GetInitialValue(listKey) is not IReadOnlyList<Dictionary<string, object?>> loaded) return "";
        for (var i = 0; i < loaded.Count; i++)
        {
            if (ReferenceEquals(Klyroo.Form.RowOrigin.Get(loaded[i]), item)) return i.ToString(CultureInfo.InvariantCulture);
        }
        return "";
    }

    public static void Hidden(RenderTreeBuilder builder, string name, string? value)
    {
        builder.OpenElement(0, "input");
        builder.AddAttribute(1, "type", "hidden");
        builder.AddAttribute(2, "name", name);
        builder.AddAttribute(3, "value", value ?? "");
        builder.CloseElement();
    }

    private static bool Carried(FieldNode field) =>
        !field.Disabled && field.Kind is not (FormFieldKind.Password or FormFieldKind.OneTimeCode or FormFieldKind.File);

    private static void WriteField(RenderTreeBuilder builder, FormEngine form, FieldNode field)
    {
        if (!Carried(field)) return;
        if (field.Kind is FormFieldKind.ArrayList or FormFieldKind.ArrayTable)
        {
            Hidden(builder, FormPostNames.Field(field.Key), "");
            var rows = form.GetArrayItems(field.Key);
            for (var i = 0; i < rows.Count; i++)
            {
                Hidden(builder, FormPostNames.Cell(field.Key, i, FormPostNames.RowOrigin), RowOrigin(form, field.Key, rows[i]));
                CarryCells(form, field, i, rows[i], field.Fields ?? [])(builder);
            }
            return;
        }
        WriteValue(builder, FormPostNames.Field(field.Key), form.GetValue(field.Key));
    }

    // One hidden input per text of the value; an empty one when the value has none, so the post still names the field.
    public static void WriteValue(RenderTreeBuilder builder, string name, object? value)
    {
        if (!TryTexts(value, out var texts)) return;
        if (texts.Count == 0)
        {
            Hidden(builder, name, "");
            return;
        }
        foreach (var text in texts) Hidden(builder, name, text);
    }

    // The value as the texts its input posts, when it is a value a post can bring back.
    public static bool TryTexts(object? value, out IReadOnlyList<string> texts)
    {
        switch (value)
        {
            case null:
                texts = [];
                return true;
            case string text:
                texts = [text];
                return true;
            case bool flag:
                texts = [flag ? "true" : "false"];
                return true;
            case IEnumerable<string> list:
                texts = list.ToList();
                return true;
            case decimal or double or float or sbyte or byte or short or ushort or int or uint or long or ulong:
                texts = [((IFormattable)value).ToString(null, CultureInfo.InvariantCulture)];
                return true;
            case DateOnly date:
                texts = [date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];
                return true;
            case TimeOnly time:
                texts = [time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)];
                return true;
            case DateTime dateTime:
                texts = [dateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)];
                return true;
            case Guid id:
                texts = [id.ToString()];
                return true;
            case Enum:
                texts = [value.ToString()!];
                return true;
            default:
                texts = [];
                return false;
        }
    }

    private static IEnumerable<FieldNode> Flatten(IEnumerable<FieldNode> fields)
    {
        foreach (var field in fields)
        {
            if (field.Ignore) continue;
            yield return field;
            if (field.Kind == FormFieldKind.Tabs)
            {
                foreach (var child in Flatten((field.Tabs ?? []).SelectMany(t => t.Fields))) yield return child;
            }
            else if (FormEngine.IsContainer(field.Kind))
            {
                foreach (var child in Flatten(field.Fields ?? [])) yield return child;
            }
        }
    }

    // Reads posted files as the file input of the field does: into memory up to MaxFileSize, and none past MaxFiles or MaxTotalBytes, so that validation
    // names the limit. A file input with nothing chosen posts one nameless empty file, which is no file.
    public static async Task<IReadOnlyList<FormFileValue>> ReadFilesAsync(FieldNode field, IReadOnlyList<IBrowserFile> files)
    {
        var chosen = files.Where(f => !string.IsNullOrEmpty(f.Name)).ToList();
        var limit = field.MaxFileSize ?? FormFileValue.DefaultMaxSize;
        var tooMany = field.MaxFiles is { } most && chosen.Count > most;
        var budget = field.MaxTotalBytes ?? long.MaxValue;
        long read = 0;
        var picked = new List<FormFileValue>();
        foreach (var file in chosen)
        {
            if (tooMany || file.Size > budget - read)
            {
                picked.Add(Unread(file, "it is beyond the limits of the field"));
                continue;
            }
            picked.Add(await ReadAsync(file, limit));
            if (file.Size <= limit) read += file.Size;
        }
        return picked;
    }

    public static async Task<FormFileValue> ReadAsync(IBrowserFile file, long limit)
    {
        if (file.Size > limit) return Unread(file, $"it is larger than the limit of {limit} bytes");
        await using var stream = file.OpenReadStream(limit);
        using var buffer = new MemoryStream(checked((int)Math.Min(file.Size, limit)));
        await stream.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        return new FormFileValue(file.Name, bytes.Length, file.ContentType, _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)), LastModified(file));
    }

    public static FormFileValue Unread(IBrowserFile file, string reason)
    {
        var name = file.Name;
        return new FormFileValue(name, file.Size, file.ContentType, _ => throw new InvalidOperationException($"'{name}' was not read: {reason}."), LastModified(file));
    }

    // A file posted by a form has no last-modified date: its IBrowserFile throws when asked for one.
    private static DateTimeOffset? LastModified(IBrowserFile file)
    {
        try
        {
            return file.LastModified;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
