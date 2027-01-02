using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The markup of a form that posts from static server rendering (FormName set, no interactivity), and the proof that nothing changes without it.
public sealed class StaticPostMarkupTests : BunitContext
{
    public StaticPostMarkupTests()
    {
        Services.AddKlyrooForm();
        Services.AddSingleton<AntiforgeryStateProvider, TestAntiforgery>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class TestAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => new("token-value", "__RequestVerificationToken");
    }

    private IRenderedComponent<KlyFormEngine<Purchase>> RenderPurchase(bool interactive, string? formName, Purchase? model = null)
    {
        SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        return Render<KlyFormEngine<Purchase>>(p => p
            .Add(x => x.Schema, PurchaseForm.Create())
            .Add(x => x.Model, model ?? PurchaseForm.Sample())
            .Add(x => x.FormName, formName));
    }

    private static string[] Values(IRenderedComponent<KlyFormEngine<Purchase>> cut, string name) =>
        cut.FindAll($"[name='{name}']").Select(e => e.GetAttribute("value") ?? "").ToArray();

    [Fact]
    public void A_named_form_posts_with_a_token_and_inputs_named_after_its_fields()
    {
        var cut = RenderPurchase(interactive: false, "order");
        var form = cut.Find("form");

        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Equal(["token-value"], Values(cut, "__RequestVerificationToken"));
        Assert.Equal(["order"], Values(cut, "kf-form[name]"));
        Assert.Equal(["Ada"], Values(cut, "kf[Customer]"));
        Assert.Equal(["Paris"], Values(cut, "kf[Address.City]"));
        Assert.Equal("number", cut.Find("[name='kf[Price]']").GetAttribute("type"));
        Assert.Equal(["9.5"], Values(cut, "kf[Price]"));
        // An unchecked box posts its hidden "false"; a checked one adds "true".
        Assert.Equal(["false", "true"], Values(cut, "kf[Express]"));
        Assert.Equal("SELECT", cut.Find("[name='kf[Color]']").TagName);
        // The marker of a multiple choice comes before its boxes.
        Assert.Equal(["", "a", "b"], Values(cut, "kf[Tags]"));
    }

    [Fact]
    public void Every_tab_of_a_static_post_stays_in_the_tab_order_and_asks_for_no_script()
    {
        SetRendererInfo(new RendererInfo("Static", false));
        DynamicTabSchema Tab(string key) => new() { Key = key, Label = key, Fields = [new DynamicFieldSchema { Key = $"{key}-name" }] };
        var schema = new DynamicFormSchema { Fields = [new DynamicFieldSchema { Key = "tabs", Kind = FormFieldKind.Tabs, Tabs = [Tab("a"), Tab("b")] }] };

        var cut = Render<KlyDynamicFormEngine>(p => p.Add(x => x.Schema, schema).Add(x => x.FormName, "tabs"));

        Assert.All(cut.FindAll("[role=tab]"), tab => Assert.False(tab.HasAttribute("tabindex")));
        Assert.All(cut.FindAll("[role=tab]"), tab => Assert.Equal("submit", tab.GetAttribute("type")));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "import");
    }

    [Fact]
    public void Rows_name_their_cells_and_the_item_they_were_loaded_from()
    {
        var cut = RenderPurchase(interactive: false, "order");

        Assert.Equal([""], Values(cut, "kf[Lines]"));
        Assert.Equal(["0"], Values(cut, "kf-rows[Lines][0][$row]"));
        Assert.Equal(["1"], Values(cut, "kf-rows[Lines][1][$row]"));
        Assert.Equal(["B2"], Values(cut, "kf-rows[Lines][1][Sku]"));
        Assert.Equal(["2"], Values(cut, "kf-rows[Lines][1][Qty]"));
    }

    [Fact]
    public void The_buttons_post_their_action_and_enter_presses_the_default_one()
    {
        var cut = RenderPurchase(interactive: false, "order");
        var buttons = cut.FindAll("button[type=submit]");

        // The first submit button of a form is the one Enter presses.
        Assert.Equal("default", buttons[0].GetAttribute("value"));
        Assert.All(buttons, b => Assert.Equal("kf-form[action]", b.GetAttribute("name")));
        Assert.Equal("add|Lines", cut.Find("[data-slot=form-array-add]").GetAttribute("value"));
        Assert.Equal("remove|Lines|1", cut.FindAll("[data-slot=form-array-remove]")[1].GetAttribute("value"));
        Assert.Equal("submit", cut.Find("[data-slot=form-action-submit]").GetAttribute("value"));
        Assert.Null(cut.Find("[data-slot=form-action-submit]").GetAttribute("formnovalidate"));
        Assert.NotNull(cut.Find("[data-slot=form-array-add]").GetAttribute("formnovalidate"));
    }

    // Without the ids that are unique per form and the numbers of the event handlers.
    private static string Normalized(string markup) =>
        System.Text.RegularExpressions.Regex.Replace(FormKit.Unscoped(markup), "blazor:([a-z:]+)=\"\\d+\"", "blazor:$1");

    [Fact]
    public void An_interactive_render_is_the_same_with_or_without_a_form_name()
    {
        var plain = RenderPurchase(interactive: true, null).Markup;
        var named = RenderPurchase(interactive: true, "order").Markup;

        Assert.Equal(Normalized(plain), Normalized(named));
        Assert.DoesNotContain("kf[", named, StringComparison.Ordinal);
        Assert.DoesNotContain("method=\"post\"", named, StringComparison.Ordinal);
    }

    [Fact]
    public void A_static_render_without_a_form_name_does_not_post()
    {
        var cut = RenderPurchase(interactive: false, null);

        Assert.Null(cut.Find("form").GetAttribute("method"));
        Assert.Empty(cut.FindAll("[name^='kf']"));
        Assert.Empty(cut.FindAll("[name='__RequestVerificationToken']"));
    }

    [Fact]
    public void A_wizard_carries_the_values_of_the_other_steps()
    {
        SetRendererInfo(new RendererInfo("Static", false));
        var schema = FormSchema.For<Purchase>(s =>
        {
            s.Step("who", "Who", g => g.Field(m => m.Customer));
            s.Step("where", "Where", g => g.Field(m => m.Address.City));
        });
        var cut = Render<KlyFormEngine<Purchase>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, PurchaseForm.Sample()).Add(x => x.FormName, "wizard"));

        Assert.Equal(["0"], cut.FindAll("[name='kf-form[step]']").Select(e => e.GetAttribute("value")).ToArray());
        Assert.Equal("text", cut.Find("[name='kf[Customer]']").GetAttribute("type"));
        // The second step is not on screen: its value travels in a hidden input.
        Assert.Equal("hidden", cut.Find("[name='kf[Address.City]']").GetAttribute("type"));
        Assert.Equal("next", cut.Find("[data-slot=form-action-next]").GetAttribute("value"));
    }

    [Fact]
    public async Task Posted_list_actions_round_trip_literal_pipes_and_percent_sequences()
    {
        SetRendererInfo(new RendererInfo("Static", false));
        const string key = "a|b%7C";
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "order",
            Fields = [new DynamicFieldSchema { Key = key, Kind = FormFieldKind.ArrayList, Fields = [new DynamicFieldSchema { Key = "sku" }] }],
        });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(x => x.Form, form).Add(x => x.FormName, "order"));
        var action = cut.Find("[data-slot=form-array-add]").GetAttribute("value")!;
        Assert.Equal("add|a%7Cb%257C", action);
        Assert.True(await Internal.FormPostHandler.RunFieldActionAsync(form.Engine, action, Xunit.TestContext.Current.CancellationToken));
        Assert.Single(form.Engine.GetArrayItems(key));
    }

    [Fact]
    public void Script_only_parts_are_left_out_and_passwords_are_not_written()
    {
        SetRendererInfo(new RendererInfo("Static", false));
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "secret",
            Fields =
            [
                new DynamicFieldSchema { Key = "password", Kind = FormFieldKind.Password, Clearable = true },
                new DynamicFieldSchema { Key = "otp", Kind = FormFieldKind.OneTimeCode },
                new DynamicFieldSchema { Key = "tags", Kind = FormFieldKind.Tag },
                new DynamicFieldSchema { Key = "doc", Kind = FormFieldKind.File },
                new DynamicFieldSchema { Key = "stars", Kind = FormFieldKind.Rating },
            ],
        }, new Dictionary<string, object?> { ["password"] = "hunter2", ["otp"] = "481632", ["tags"] = new List<string> { "a", "b" } });
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(x => x.Form, form).Add(x => x.FormName, "secret"));

        Assert.DoesNotContain("481632", cut.Markup);
        Assert.Null(cut.Find("[name='kf[password]']").GetAttribute("value"));
        Assert.Empty(cut.FindAll("[data-slot=form-password-toggle]"));
        Assert.Empty(cut.FindAll("[data-slot=form-control-clear]"));
        Assert.Equal("a, b", cut.Find("[name='kf[tags]']").GetAttribute("value"));
        Assert.Equal("multipart/form-data", cut.Find("form").GetAttribute("enctype"));
        Assert.Equal("file", cut.Find("input[type=file]").GetAttribute("type"));
        Assert.Equal("kf-files[doc]", cut.Find("input[type=file]").GetAttribute("name"));
        Assert.Equal(6, cut.FindAll("[name='kf[stars]']").Count);
    }

    [Fact]
    public void A_dynamic_page_posts_too()
    {
        SetRendererInfo(new RendererInfo("Static", false));
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "page",
            Sections = [new DynamicSectionSchema { Key = "main", Label = "Main", Fields = [new DynamicFieldSchema { Key = "name", Kind = FormFieldKind.Text }] }],
        });
        var cut = Render<KlyDynamicFormPage>(p => p.Add(x => x.Form, form).Add(x => x.FormName, "page"));

        Assert.Equal("post", cut.Find("form").GetAttribute("method"));
        Assert.NotEmpty(cut.FindAll("[name='kf[name]']"));
        Assert.Equal("submit", cut.Find("[data-slot=form-page-submit]").GetAttribute("value"));
    }
}
