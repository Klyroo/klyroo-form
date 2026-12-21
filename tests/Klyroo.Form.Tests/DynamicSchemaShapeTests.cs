using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// A runtime schema can be built from data a user edits. A shape that would make the engine recurse without end must be refused with an exception, not
// overflow the stack, which ends the process (the whole server, on Blazor Server).
public sealed class DynamicSchemaShapeTests
{
    private static DynamicFieldSchema Nest(int depth)
    {
        var field = new DynamicFieldSchema { Key = "leaf" };
        for (var i = 1; i < depth; i++)
        {
            field = new DynamicFieldSchema { Key = $"group{i}", Kind = FormFieldKind.Group, Fields = [field] };
        }
        return field;
    }

    [Fact]
    public void A_field_that_contains_itself_is_refused()
    {
        var children = new List<DynamicFieldSchema>();
        var group = new DynamicFieldSchema { Key = "loop", Kind = FormFieldKind.Group, Fields = children };
        children.Add(new DynamicFieldSchema { Key = "inner", Kind = FormFieldKind.Card, Fields = [group] });

        var error = Assert.Throws<ArgumentException>(() => new DynamicFormController(new DynamicFormSchema { FormKey = "cycle", Fields = [group] }));
        Assert.Contains("'loop' inside itself", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tab_that_contains_itself_is_refused()
    {
        var fields = new List<DynamicFieldSchema>();
        var tab = new DynamicTabSchema { Key = "general", Label = "General", Fields = fields };
        fields.Add(new DynamicFieldSchema { Key = "tabs", Kind = FormFieldKind.Tabs, Tabs = [tab] });

        Assert.Throws<ArgumentException>(() => new DynamicFormController(new DynamicFormSchema { FormKey = "cycle", Fields = [.. fields] }));
    }

    [Fact]
    public void Nesting_is_limited_in_depth()
    {
        var form = new DynamicFormController(new DynamicFormSchema { FormKey = "deep", Fields = [Nest(DynamicCompiler.MaxDepth)] });
        Assert.Contains(form.Engine.AllFields, f => f.Key == "leaf");

        var error = Assert.Throws<ArgumentException>(() => new DynamicFormController(new DynamicFormSchema { FormKey = "deeper", Fields = [Nest(DynamicCompiler.MaxDepth + 1)] }));
        Assert.Contains("64 levels", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_used_in_two_places_is_not_a_cycle()
    {
        var shared = new DynamicFieldSchema { Key = "note" };
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "shared",
            Fields =
            [
                new DynamicFieldSchema { Key = "a", Kind = FormFieldKind.Group, Fields = [shared] },
                new DynamicFieldSchema { Key = "b", Kind = FormFieldKind.Card, Fields = [shared] },
            ],
        });

        Assert.Equal(2, form.Engine.AllFields.Count(f => f.Key == "note"));
    }
}
