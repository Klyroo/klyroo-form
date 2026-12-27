using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The rows of a repeatable list keep their elements when a row above them goes, and removing a row leaves the focus on the list.
public sealed class ListRowTests : BunitContext
{
    private const string ModulePath = "./_content/Klyroo.Form/klyroo-form.js";

    private readonly BunitJSModuleInterop _module;

    public ListRowTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
        _module = JSInterop.SetupModule(ModulePath);
        _module.Mode = JSRuntimeMode.Loose;
    }

    // A component with an identity of its own in each cell: it stands for the state a control keeps (the focus, a selection, a text being typed).
    private sealed class Probe : ComponentBase
    {
        [Parameter] public string? Value { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "data-probe", Value);
            builder.CloseElement();
        }
    }

    private static readonly Dictionary<string, RenderFragment<DynamicControlContext>> Templates = new()
    {
        ["probe"] = context => builder =>
        {
            builder.OpenComponent<Probe>(0);
            builder.AddAttribute(1, nameof(Probe.Value), context.Value?.ToString());
            builder.CloseComponent();
        },
    };

    private IRenderedComponent<KlyDynamicFormEngine> Render(params string[] names)
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "rows",
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "lines",
                    Label = "Lines",
                    Kind = FormFieldKind.ArrayList,
                    Fields = [new DynamicFieldSchema { Key = "name", Label = "Name", Kind = FormFieldKind.Custom, CustomKey = "probe" }],
                },
            ],
        });
        form.SetValue("lines", names.Select(n => new Dictionary<string, object?> { ["name"] = n }).ToList());
        return Render<KlyDynamicFormEngine>(p => p.Add(c => c.Form, form).Add(c => c.FieldTemplates, Templates));
    }

    private static Probe[] Probes(IRenderedComponent<KlyDynamicFormEngine> cut) => [.. cut.FindComponents<Probe>().Select(p => p.Instance)];

    private string[] FocusedIds() =>
        [.. _module.Invocations.Where(i => i.Identifier == "focusById").Select(i => (string)i.Arguments[0]!)];

    [Fact]
    public void Removing_a_row_keeps_the_components_of_the_rows_below_it()
    {
        var cut = Render("a", "b", "c");
        var before = Probes(cut);
        Assert.Equal(3, before.Length);

        cut.FindAll("[data-slot=form-array-remove]")[0].Click();

        var after = Probes(cut);
        Assert.Equal(["b", "c"], after.Select(p => p.Value));
        Assert.Same(before[1], after[0]);
        Assert.Same(before[2], after[1]);
    }

    [Fact]
    public void Removing_a_row_moves_the_focus_to_the_row_that_takes_its_place()
    {
        var cut = Render("a", "b", "c");

        cut.FindAll("[data-slot=form-array-remove]")[1].Click();

        var target = Assert.Single(FocusedIds());
        Assert.EndsWith("-lines-item-1", target, StringComparison.Ordinal);
        Assert.Equal(target, cut.FindAll("[data-slot=form-array-item]")[1].Id);
    }

    [Fact]
    public void Removing_the_last_row_moves_the_focus_to_the_add_button()
    {
        var cut = Render("a", "b");

        cut.FindAll("[data-slot=form-array-remove]")[1].Click();

        var target = Assert.Single(FocusedIds());
        Assert.Equal(target, cut.Find("[data-slot=form-array-add]").Id);
    }

    [Fact]
    public void Removing_the_only_row_moves_the_focus_to_the_add_button()
    {
        var cut = Render("a");

        cut.Find("[data-slot=form-array-remove]").Click();

        var target = Assert.Single(FocusedIds());
        Assert.Equal(target, cut.Find("[data-slot=form-array-add]").Id);
    }
}
