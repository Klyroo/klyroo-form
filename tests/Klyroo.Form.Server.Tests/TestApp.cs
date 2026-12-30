using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Klyroo.Form.Server.Tests.App;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Klyroo.Form.Server.Tests;

// An ASP.NET Core app that renders the test pages in static server rendering, with antiforgery and request localization (?culture=fr-FR), behind TestServer.
public sealed class TestApp : IAsyncDisposable
{
    private readonly WebApplication _app;

    private TestApp(WebApplication app, Store store)
    {
        _app = app;
        Store = store;
        Client = app.GetTestClient();
    }

    public Store Store { get; }

    public HttpClient Client { get; }

    public static async Task<TestApp> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var store = new Store();
        builder.Services.AddSingleton(store);
        builder.Services.AddRazorComponents();
        builder.Services.AddKlyrooForm();
        var app = builder.Build();
        var cultures = new[] { "en-US", "fr-FR" }.Select(CultureInfo.GetCultureInfo).ToList();
        app.UseRequestLocalization(new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture("en-US"),
            SupportedCultures = cultures,
            SupportedUICultures = cultures,
        });
        app.UseAntiforgery();
        app.MapRazorComponents<App.App>();
        await app.StartAsync();
        return new TestApp(app, store);
    }

    // Loads a page: the form, and the antiforgery cookie its token goes with.
    public async Task<Page> GetAsync(string url)
    {
        using var response = await Client.GetAsync(new Uri(url, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await Page.ReadAsync(url, response, Cookies(response, []));
    }

    private static Dictionary<string, string> Cookies(HttpResponseMessage response, Dictionary<string, string> previous)
    {
        var cookies = new Dictionary<string, string>(previous);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                var pair = value.Split(';')[0].Split('=', 2);
                cookies[pair[0]] = pair[1];
            }
        }
        return cookies;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    // A page as a browser holds it: what a form posts is what its inputs hold, in document order, and only the button pressed.
    public sealed class Page
    {
        private Page(string url, HttpStatusCode status, string html, IHtmlDocument document, Dictionary<string, string> cookies, Uri? location)
        {
            Url = url;
            Status = status;
            Html = html;
            Document = document;
            CookieJar = cookies;
            Location = location;
        }

        public string Url { get; }

        public HttpStatusCode Status { get; }

        public string Html { get; }

        public IHtmlDocument Document { get; }

        public Uri? Location { get; }

        private Dictionary<string, string> CookieJar { get; }

        public static async Task<Page> ReadAsync(string url, HttpResponseMessage response, Dictionary<string, string> cookies)
        {
            var html = await response.Content.ReadAsStringAsync();
            var document = new HtmlParser().ParseDocument(html);
            return new Page(url, response.StatusCode, html, document, cookies, response.Headers.Location);
        }

        public IHtmlFormElement Form(string name) =>
            Document.QuerySelectorAll("form").OfType<IHtmlFormElement>().Single(f => f.QuerySelector($"input[name='kf-form[name]'][value='{name}']") is not null);

        // Sets the value of an input, a textarea or a select by name, as typing or picking would.
        public Page Fill(string form, string name, string value)
        {
            var element = Form(form).QuerySelectorAll($"[name='{name}']").First(e => e is not IHtmlInputElement { Type: "hidden" });
            switch (element)
            {
                case IHtmlSelectElement select:
                    foreach (var option in select.Options) option.IsSelected = option.Value == value;
                    break;
                case IHtmlTextAreaElement area:
                    area.Value = value;
                    break;
                case IHtmlInputElement input:
                    input.Value = value;
                    break;
            }
            return this;
        }

        // Posts a text that a number input would refuse to hold, as a client that is no browser can.
        public Page FillText(string form, string name, string value)
        {
            Form(form).QuerySelectorAll($"input[name='{name}']").OfType<IHtmlInputElement>().First(i => i.Type != "hidden").Type = "text";
            return Fill(form, name, value);
        }

        // Checks or unchecks the box or radio of a name with that value.
        public Page Check(string form, string name, string value, bool on = true)
        {
            var input = Form(form).QuerySelectorAll($"input[name='{name}']").OfType<IHtmlInputElement>().Single(i => i.Type is "checkbox" or "radio" && i.Value == value);
            input.IsChecked = on;
            return this;
        }

        // Posts a form with one of its buttons (by the action it posts), with files for file inputs, as a browser would.
        public async Task<Page> PostAsync(HttpClient client, string form, string action, Dictionary<string, (string Name, string Content)>? files = null)
        {
            var element = Form(form);
            using var content = new MultipartFormDataContent();
            foreach (var field in element.Elements)
            {
                switch (field)
                {
                    case IHtmlButtonElement button:
                        if (button.Name is { Length: > 0 } && button.Value == action) content.Add(new StringContent(button.Value), button.Name);
                        break;
                    case IHtmlInputElement input when !string.IsNullOrEmpty(input.Name) && !input.IsDisabled:
                        if (input.Type == "file")
                        {
                            if (files is not null && files.TryGetValue(input.Name!, out var file))
                            {
                                content.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(file.Content)), input.Name!, file.Name);
                            }
                            break;
                        }
                        if (input.Type is "checkbox" or "radio" && !input.IsChecked) break;
                        content.Add(new StringContent(input.Value ?? ""), input.Name!);
                        break;
                    case IHtmlTextAreaElement area when !string.IsNullOrEmpty(area.Name) && !area.IsDisabled:
                        content.Add(new StringContent(area.Value), area.Name);
                        break;
                    case IHtmlSelectElement select when !string.IsNullOrEmpty(select.Name) && !select.IsDisabled:
                        foreach (var option in select.Options.Where(o => o.IsSelected)) content.Add(new StringContent(option.Value), select.Name);
                        break;
                }
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Url, UriKind.Relative)) { Content = content };
            request.Headers.Add("Cookie", string.Join("; ", CookieJar.Select(c => $"{c.Key}={c.Value}")));
            using var response = await client.SendAsync(request);
            return await ReadAsync(Url, response, Cookies(response, CookieJar));
        }

        public string[] Values(string form, string name) =>
            Form(form).QuerySelectorAll($"[name='{name}']").Select(e => e.GetAttribute("value") ?? e.TextContent).ToArray();

        public string Text => Regex.Replace(Document.Body?.TextContent ?? "", @"\s+", " ");
    }
}
