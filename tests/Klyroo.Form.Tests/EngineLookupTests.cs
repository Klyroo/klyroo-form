using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// The renderer asks the engine for the error and the dirty state of each field on every render, so these lookups read one key instead of building the
// whole dictionary or list: they must say exactly what Errors and DirtyPaths say.
public sealed class EngineLookupTests
{
    private static readonly DynamicFieldSchema Lines = new()
    {
        Key = "lines",
        Kind = FormFieldKind.ArrayTable,
        Fields =
        [
            new DynamicFieldSchema { Key = "sku", Required = true },
            new DynamicFieldSchema { Key = "note", Required = true, VisibleWhen = f => f.GetValue<bool>("showNotes") },
        ],
    };

    private static DynamicFormController Form() => new(new DynamicFormSchema
    {
        FormKey = "lookup",
        IgnoreDirtyPaths = ["draft"],
        Fields =
        [
            new DynamicFieldSchema { Key = "name", Required = true },
            new DynamicFieldSchema { Key = "email", Required = true },
            new DynamicFieldSchema { Key = "showNotes", Kind = FormFieldKind.Checkbox },
            new DynamicFieldSchema { Key = "draft" },
            new DynamicFieldSchema { Key = "draft.title" },
            new DynamicFieldSchema { Key = "drafts" },
            Lines,
        ],
    });

    private static void SameAsErrors(DynamicFormController form)
    {
        var paths = form.Errors.Keys
            .Concat(["name", "email", "showNotes", "lines", "lines[0].sku", "lines[0].note", "lines[1].sku", "lines[1].note", "lines[2].sku", "$form", "nothing"])
            .Distinct();
        foreach (var path in paths)
        {
            Assert.Equal(form.Errors.GetValueOrDefault(path), form.GetError(path));
        }
    }

    private static void SameAsDirtyPaths(DynamicFormController form)
    {
        foreach (var key in new[] { "name", "email", "showNotes", "draft", "draft.title", "drafts", "lines", "nothing" })
        {
            Assert.Equal(form.DirtyPaths.Contains(key), form.Engine.IsFieldDirty(key));
        }
        Assert.Equal(form.DirtyPaths.Count > 0, form.IsDirty);
    }

    [Fact]
    public void GetError_says_what_Errors_says()
    {
        var form = Form();
        SameAsErrors(form);

        form.AddArrayItem(Lines.Key);
        form.AddArrayItem(Lines.Key);
        form.SetValue("showNotes", true);
        form.Validate();
        SameAsErrors(form);
        Assert.NotNull(form.GetError("lines[1].note"));

        // A column that is hidden takes the errors of its cells out of effect, and a removed row takes its own.
        form.SetValue("showNotes", false);
        SameAsErrors(form);
        Assert.Null(form.GetError("lines[1].note"));
        form.RemoveArrayItem("lines", 1);
        SameAsErrors(form);

        // A custom error wins over the validation error of the field.
        form.SetError("name", "Taken");
        form.SetError("lines[0].sku", "Unknown");
        form.SetFormError("Try again");
        SameAsErrors(form);
        Assert.Equal("Taken", form.GetError("name"));

        form.SetValue("name", "Ada", markTouched: true);
        SameAsErrors(form);
    }

    [Fact]
    public void IsFieldDirty_says_what_DirtyPaths_says()
    {
        var form = Form();
        SameAsDirtyPaths(form);

        form.SetValue("draft", "x");
        form.SetValue("draft.title", "x");
        SameAsDirtyPaths(form);
        Assert.False(form.IsDirty);

        form.SetValue("drafts", "x");
        form.SetValue("nothing", "x");
        form.AddArrayItem(Lines.Key);
        SameAsDirtyPaths(form);
        Assert.True(form.Engine.IsFieldDirty("drafts"));

        form.SetValue("drafts", null);
        form.SetValue("nothing", null);
        form.RemoveArrayItem("lines", 0);
        SameAsDirtyPaths(form);
        Assert.False(form.IsDirty);
    }
}
