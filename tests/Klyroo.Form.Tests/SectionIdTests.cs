using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The sections of a form page carry ids of their form, like its fields: two pages of one schema on one page do not share them.
public sealed class SectionIdTests : BunitContext
{
    public SectionIdTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<KlyDynamicFormPage> Page() =>
        Render<KlyDynamicFormPage>(p => p.Add(x => x.Form, new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "profile",
            Sections =
            [
                new DynamicSectionSchema { Key = "who", Label = "Who", Fields = [new DynamicFieldSchema { Key = "name", Label = "Name" }] },
                new DynamicSectionSchema { Key = "where", Label = "Where", Fields = [new DynamicFieldSchema { Key = "city", Label = "City" }] },
            ],
        })));

    private static string[] SectionIds(IRenderedComponent<KlyDynamicFormPage> cut) =>
        [.. cut.FindAll("[data-slot=form-page-section]").Select(s => s.Id!)];

    [Fact]
    public void Two_pages_of_one_schema_give_their_sections_different_ids()
    {
        var first = Page();
        var second = Page();

        var ids = SectionIds(first).Concat(SectionIds(second)).ToList();

        Assert.Equal(4, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain("who", ids);
    }

    [Fact]
    public void The_navigation_links_point_at_the_ids_of_their_sections()
    {
        var cut = Page();

        var links = cut.FindAll("[data-slot=form-page-nav-item]").Select(a => a.GetAttribute("href")).ToArray();

        Assert.Equal(SectionIds(cut).Select(id => "#" + id), links);
        Assert.All(SectionIds(cut), id => Assert.EndsWith("-section", id, StringComparison.Ordinal));
    }
}
