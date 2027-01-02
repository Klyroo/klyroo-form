using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Klyroo.Form.Internal;

// What a shell does with a post from static server rendering: it reads the values into the engine (FormPostBinder), puts back the open tabs and the step
// the page showed, then runs the action of the button that posted (a submit, Next, Back, a row added or removed, a tab, a button field).
internal static class FormPostHandler
{
    public const string Default = "default";
    public const string Submit = "submit";
    public const string Next = "next";
    public const string Previous = "prev";
    public const string Reset = "reset";
    public const string Cancel = "cancel";

    // The attributes of a button of the shell that posts the action, when the form posts; splatted last, they replace type="button".
    public static Dictionary<string, object>? Action(bool posts, string action, bool validate = false)
    {
        if (!posts) return null;
        var attributes = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["type"] = "submit",
            ["name"] = FormPostNames.MetaField(FormPostNames.ActionMeta),
            ["value"] = action,
        };
        // Only a submit and Next leave validation to the browser rules the inputs carry; the form validates on the server anyway (novalidate on the form).
        if (!validate) attributes["formnovalidate"] = true;
        return attributes;
    }

    // Reads the post into the engine. Returns the action to run, or null when the post is not for this form.
    public static async Task<string?> BindAsync(
        FormEngine form,
        string formName,
        Dictionary<string, string[]>? meta,
        Dictionary<string, string[]>? values,
        Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>? rows,
        Dictionary<string, IReadOnlyList<IBrowserFile>>? files)
    {
        if (meta is null || Last(meta, FormPostNames.NameMeta) != formName) return null;
        var action = Last(meta, FormPostNames.ActionMeta) is { Length: > 0 } posted ? posted : Default;
        // Reset brings back the values the form was loaded with, which is what a new request starts from; Cancel leaves them alone.
        if (action is Reset or Cancel) return action;

        var fileValues = new Dictionary<string, IReadOnlyList<FormFileValue>>(StringComparer.Ordinal);
        if (files is not null)
        {
            foreach (var field in form.AllFields.Where(f => f.Kind == FormFieldKind.File && !f.Disabled))
            {
                if (files.TryGetValue(field.Key, out var chosen)) fileValues[field.Key] = await FormPostMarkup.ReadFilesAsync(field, chosen);
            }
        }
        await FormPostBinder.BindAsync(form, new FormPostData
        {
            Values = values ?? [],
            Rows = rows ?? [],
            Files = fileValues,
        }, CultureInfo.CurrentCulture);

        var ui = FormUiState.For(form);
        foreach (var (key, tabs) in meta)
        {
            if (key.StartsWith(FormPostNames.TabMetaPrefix, StringComparison.Ordinal) && Last(tabs) is { Length: > 0 } tab)
            {
                ui.ActiveTabs[key[FormPostNames.TabMetaPrefix.Length..]] = tab;
            }
        }
        if (form.IsStepped && int.TryParse(Last(meta, FormPostNames.StepMeta), NumberStyles.None, CultureInfo.InvariantCulture, out var step))
        {
            form.GoToStep(step);
        }
        return action;
    }

    // Runs the action of a list (add|list, remove|list|row), a tab (tab|tabs|tab) or a button field (button|key). False for any other action.
    public static async Task<bool> RunFieldActionAsync(FormEngine form, string action, CancellationToken cancellationToken)
    {
        var parts = action.Split('|', 4);
        // Split before decoding so a literal pipe in a field or tab key stays in that key.
        if (parts.Length > 1) parts[1] = Uri.UnescapeDataString(parts[1]);
        if (parts.Length == 3 && parts[0] == "tab") parts[2] = Uri.UnescapeDataString(parts[2]);
        switch (parts[0])
        {
            case "add" when parts.Length == 2 && Find(form, parts[1]) is { Kind: FormFieldKind.ArrayList or FormFieldKind.ArrayTable } list:
                if (!form.IsFieldDisabled(list)) form.AddArrayItem(list);
                return true;
            case "remove" when parts.Length == 3 && Find(form, parts[1]) is { Kind: FormFieldKind.ArrayList or FormFieldKind.ArrayTable } list
                && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var row):
                if (!form.IsFieldDisabled(list)) form.RemoveArrayItem(list.Key, row);
                return true;
            case "tab" when parts.Length == 3 && Find(form, parts[1]) is { Kind: FormFieldKind.Tabs } tabs && tabs.Tabs!.Any(t => t.Key == parts[2]):
                FormUiState.For(form).ActiveTabs[tabs.Key] = parts[2];
                return true;
            case "button" when parts.Length == 2 && Find(form, parts[1]) is { Kind: FormFieldKind.Button, OnClick: { } click } button:
                if (form.ShouldRenderField(button) && !form.IsFieldDisabled(button)) await click(form, cancellationToken);
                return true;
            default:
                return false;
        }
    }

    // The top fields a shell does not hand to a field view (another step, a hidden section or field): their values travel in hidden inputs.
    public static IEnumerable<FieldNode> NotShown(FormEngine form, IEnumerable<FieldNode> shown)
    {
        var all = form.IsStepped ? form.Schema.Steps.SelectMany(s => s.Fields)
            : form.Schema.Sections.Count > 0 ? form.Schema.Sections.SelectMany(s => s.Fields)
            : form.Schema.Fields;
        var visible = shown.ToHashSet();
        return all.Where(f => !visible.Contains(f));
    }

    // A file field is posted as multipart form data.
    public static string? EncodingType(FormEngine form) =>
        form.AllFields.Any(f => f.Kind == FormFieldKind.File) ? "multipart/form-data" : null;

    private static FieldNode? Find(FormEngine form, string key)
    {
        var top = form.IsStepped ? form.Schema.Steps.SelectMany(s => s.Fields)
            : form.Schema.Sections.Count > 0 ? form.Schema.Sections.SelectMany(s => s.Fields)
            : form.Schema.Fields;
        return Walk(top).FirstOrDefault(f => f.Key == key);
    }

    private static IEnumerable<FieldNode> Walk(IEnumerable<FieldNode> fields)
    {
        foreach (var field in fields)
        {
            if (field.Ignore) continue;
            yield return field;
            var children = field.Kind == FormFieldKind.Tabs ? (field.Tabs ?? []).SelectMany(t => t.Fields)
                : FormEngine.IsContainer(field.Kind) ? field.Fields ?? []
                : [];
            foreach (var child in Walk(children)) yield return child;
        }
    }

    private static string? Last(Dictionary<string, string[]> values, string key) =>
        values.TryGetValue(key, out var all) ? Last(all) : null;

    private static string? Last(string[] values) => values.Length == 0 ? null : values[^1];
}
