using System.Net;
using Xunit;

namespace Klyroo.Form.Server.Tests;

// Forms rendered by a real ASP.NET Core app in static server rendering, posted as a browser posts them: antiforgery, form binding, server validation,
// the errors rendered again, OnSave and its redirect.
public sealed class StaticPostTests : IAsyncLifetime
{
    private TestApp _app = default!;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task A_named_form_renders_to_post_with_its_token()
    {
        var page = await _app.GetAsync("/purchase");
        var form = page.Form("purchase");

        Assert.Equal("post", form.Method);
        Assert.Equal(["purchase"], page.Values("purchase", "_handler"));
        Assert.Single(page.Values("purchase", "__RequestVerificationToken"));
        Assert.Equal(["Ada"], page.Values("purchase", "kf[Customer]"));
        Assert.Equal(["Paris"], page.Values("purchase", "kf[Address.City]"));
    }

    [Fact]
    public async Task A_post_without_a_token_is_refused()
    {
        using var content = new FormUrlEncodedContent([new("_handler", "purchase"), new("kf-form[name]", "purchase"), new("kf-form[action]", "submit")]);
        using var response = await _app.Client.PostAsync(new Uri("/purchase", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_app.Store.Saved);
    }

    [Fact]
    public async Task An_invalid_post_renders_the_form_again_with_its_errors()
    {
        var page = await _app.GetAsync("/purchase");
        page.Fill("purchase", "kf[Customer]", "").Fill("purchase", "kf[Address.City]", "").Fill("purchase", "kf-rows[Lines][1][Sku]", "");

        var result = await page.PostAsync(_app.Client, "purchase", "submit");

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.Empty(_app.Store.Saved);
        var form = result.Form("purchase");
        Assert.NotNull(form.QuerySelector("[data-form-field=Customer] [data-slot=form-field-error]"));
        Assert.NotNull(form.QuerySelector("[data-form-field='Address.City'] [data-slot=form-field-error]"));
        Assert.NotNull(form.QuerySelector("[data-slot=form-array-cell-error]"));
        // Without script the summary links to the fields.
        Assert.Contains(form.QuerySelectorAll("[data-slot=form-error-summary-link]"), a => a.TagName == "A" && a.GetAttribute("href")!.StartsWith('#'));
        // What the user typed is still there.
        Assert.Equal(["2"], result.Values("purchase", "kf[Quantity]"));
        Assert.Equal(["A1"], result.Values("purchase", "kf-rows[Lines][0][Sku]"));
    }

    [Fact]
    public async Task A_valid_post_saves_the_model_and_follows_the_redirect_of_OnSubmit()
    {
        var page = await _app.GetAsync("/purchase");
        page.Fill("purchase", "kf[Customer]", "Grace")
            .Fill("purchase", "kf[Address.City]", "Lyon")
            .Fill("purchase", "kf[Price]", "12.5")
            .Fill("purchase", "kf[Delivery]", "2026-12-31")
            .Check("purchase", "kf[Express]", "true")
            .Fill("purchase", "kf[Color]", "blue")
            .Check("purchase", "kf[Tags]", "b")
            .Fill("purchase", "kf-rows[Lines][0][Sku]", "A9");

        var result = await page.PostAsync(_app.Client, "purchase", "submit");

        Assert.Equal(HttpStatusCode.Redirect, result.Status);
        Assert.EndsWith("/done", result.Location!.ToString(), StringComparison.Ordinal);
        var saved = Assert.Single(_app.Store.Saved);
        Assert.Equal(("Grace", "Lyon", 12.5m), (saved.Customer, saved.Address.City, saved.Price));
        Assert.Equal(new DateOnly(2026, 12, 31), saved.Delivery);
        Assert.True(saved.Express);
        Assert.Equal("blue", saved.Color);
        Assert.Equal(["b"], saved.Tags);
        // The items were written in place: a member the form does not edit survives the post.
        Assert.Equal(("A9", "first"), (saved.Lines[0].Sku, saved.Lines[0].Note));
        Assert.Equal(("B2", "second"), (saved.Lines[1].Sku, saved.Lines[1].Note));
    }

    // A number input posts the invariant form whatever the culture, where German reads a dot as a group separator.
    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-DE")]
    public async Task A_number_input_posts_the_same_number_in_every_culture(string culture)
    {
        var page = await _app.GetAsync($"/purchase?culture={culture}");
        page.Fill("purchase", "kf[Price]", "1234.5");

        var result = await page.PostAsync(_app.Client, "purchase", "submit");

        Assert.Equal(HttpStatusCode.Redirect, result.Status);
        Assert.Equal(1234.5m, Assert.Single(_app.Store.Saved).Price);
    }

    [Fact]
    public async Task Numbers_follow_the_culture_of_the_request()
    {
        var page = await _app.GetAsync("/purchase?culture=fr-FR");
        page.FillText("purchase", "kf[Price]", "1 234,5");

        var result = await page.PostAsync(_app.Client, "purchase", "submit");

        Assert.Equal(HttpStatusCode.Redirect, result.Status);
        Assert.Equal(1234.5m, Assert.Single(_app.Store.Saved).Price);
    }

    [Fact]
    public async Task Text_that_is_no_number_is_an_error_and_never_a_guess()
    {
        var page = await _app.GetAsync("/purchase");
        page.FillText("purchase", "kf[Price]", "1,5");

        var result = await page.PostAsync(_app.Client, "purchase", "submit");

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.Empty(_app.Store.Saved);
        Assert.Contains("Enter a valid value", result.Form("purchase").QuerySelector("[data-form-field=Price]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_are_added_and_removed_by_posting_and_keep_their_items()
    {
        var page = await _app.GetAsync("/purchase");

        var added = await page.PostAsync(_app.Client, "purchase", "add|Lines");
        Assert.Equal([""], added.Values("purchase", "kf-rows[Lines][2][$row]"));
        // Adding a row validates nothing.
        Assert.Empty(added.Form("purchase").QuerySelectorAll("[data-slot=form-array-cell-error]"));

        added.Fill("purchase", "kf-rows[Lines][2][Sku]", "C3");
        var removed = await added.PostAsync(_app.Client, "purchase", "remove|Lines|0");
        Assert.Equal(["1"], removed.Values("purchase", "kf-rows[Lines][0][$row]"));
        Assert.Equal(["C3"], removed.Values("purchase", "kf-rows[Lines][1][Sku]"));
        Assert.Empty(removed.Values("purchase", "kf-rows[Lines][2][Sku]"));

        var result = await removed.PostAsync(_app.Client, "purchase", "submit");
        Assert.Equal(HttpStatusCode.Redirect, result.Status);
        var saved = Assert.Single(_app.Store.Saved);
        Assert.Equal([("B2", "second"), ("C3", "")], saved.Lines.Select(l => (l.Sku, l.Note)).ToArray());
    }

    [Fact]
    public async Task A_wizard_moves_step_by_step_and_carries_what_was_typed()
    {
        var page = await _app.GetAsync("/wizard");

        // Next validates the step.
        var refused = await page.PostAsync(_app.Client, "wizard", "next");
        Assert.Equal(["0"], refused.Values("wizard", "kf-form[step]"));
        Assert.NotNull(refused.Form("wizard").QuerySelector("[data-form-field=Customer] [data-slot=form-field-error]"));

        refused.Fill("wizard", "kf[Customer]", "Ada");
        // Enter in a field presses the default button, which is Next before the last step.
        var second = await refused.PostAsync(_app.Client, "wizard", "default");
        Assert.Equal(["1"], second.Values("wizard", "kf-form[step]"));
        Assert.Equal(["Ada"], second.Values("wizard", "kf[Customer]"));
        Assert.Equal("hidden", second.Form("wizard").QuerySelector("[name='kf[Customer]']")!.GetAttribute("type"));

        var back = await second.PostAsync(_app.Client, "wizard", "prev");
        Assert.Equal(["0"], back.Values("wizard", "kf-form[step]"));
        Assert.Equal(["Ada"], back.Values("wizard", "kf[Customer]"));

        var third = await back.PostAsync(_app.Client, "wizard", "next");
        third.Fill("wizard", "kf[Address.City]", "Lyon");
        await third.PostAsync(_app.Client, "wizard", "submit");

        var saved = Assert.Single(_app.Store.Saved);
        Assert.Equal(("Ada", "Lyon"), (saved.Customer, saved.Address.City));
    }

    [Fact]
    public async Task Each_form_of_a_page_binds_only_its_own_post()
    {
        var page = await _app.GetAsync("/two");
        page.Fill("second", "kf[note]", "hello")
            .Fill("second", "kf[when]", "2026-05-01")
            .Check("second", "kf[size]", "l")
            .Check("second", "kf[tags]", "y")
            .Check("second", "kf[stars]", "4")
            .Check("second", "kf[agree]", "true");

        var result = await page.PostAsync(_app.Client, "second", "submit");

        Assert.Equal(HttpStatusCode.OK, result.Status);
        var (form, values) = Assert.Single(_app.Store.Posted);
        Assert.Equal("second", form);
        Assert.Equal("hello", values["note"]);
        Assert.Equal("2026-05-01", values["when"]);
        Assert.Equal("l", values["size"]);
        Assert.Equal(["y"], Assert.IsAssignableFrom<IEnumerable<string>>(values["tags"]));
        Assert.Equal(4, Convert.ToInt32(values["stars"], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(true, values["agree"]);
        // The other form was not posted: it shows no error.
        Assert.Empty(result.Form("first").QuerySelectorAll("[data-slot=form-field-error]"));
    }

    [Fact]
    public async Task Files_are_posted_and_read_within_the_limit_of_the_field()
    {
        var page = await _app.GetAsync("/upload");
        Assert.Equal("multipart/form-data", page.Form("upload").Enctype);
        page.Fill("upload", "kf[Title]", "Notes");

        var result = await page.PostAsync(_app.Client, "upload", "submit", new() { ["kf-files[Document]"] = ("notes.txt", "hello") });

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.Equal([("notes.txt", "hello")], _app.Store.Files);

        var tooBig = await page.PostAsync(_app.Client, "upload", "submit", new() { ["kf-files[Document]"] = ("big.txt", new string('x', 2048)) });
        Assert.Single(_app.Store.Files);
        Assert.NotNull(tooBig.Form("upload").QuerySelector("[data-form-field=Document] [data-slot=form-field-error]"));
    }

    [Fact]
    public async Task Loaded_options_are_in_the_page_and_a_post_chooses_from_those_of_the_posted_values()
    {
        var page = await _app.GetAsync("/trip");
        // The page waited for the options: without script nothing could bring them later.
        Assert.Equal(["Paris", "Lyon"], page.Form("trip").QuerySelectorAll("[data-form-field=City] option").Select(o => o.TextContent).Skip(1));
        Assert.Equal(["lyon"], page.Values("trip", "kf[City]"));

        // The old city with the new country: not a choice any more, and the page that answers offers the right ones.
        page.Fill("trip", "kf[Country]", "IT");
        var refused = await page.PostAsync(_app.Client, "trip", "submit");
        Assert.Empty(_app.Store.Trips);
        Assert.NotNull(refused.Form("trip").QuerySelector("[data-form-field=City] [data-slot=form-field-error]"));
        Assert.Equal(["Rome"], refused.Form("trip").QuerySelectorAll("[data-form-field=City] option").Select(o => o.TextContent).Skip(1));

        refused.Fill("trip", "kf[City]", "rome").Fill("trip", "kf[Nights]", "3");
        await refused.PostAsync(_app.Client, "trip", "submit");

        var trip = Assert.Single(_app.Store.Trips);
        Assert.Equal(("IT", "rome", 240m), (trip.Country, trip.City, trip.Price));
    }

    [Fact]
    public async Task A_computed_field_is_shown_and_what_a_post_says_about_it_is_ignored()
    {
        var page = await _app.GetAsync("/trip");
        Assert.Equal("160", page.Form("trip").QuerySelector("[data-form-field=Price] input")!.GetAttribute("value"));

        page.Fill("trip", "kf[Price]", "1");
        await page.PostAsync(_app.Client, "trip", "submit");

        Assert.Equal(160m, Assert.Single(_app.Store.Trips).Price);
    }
}
