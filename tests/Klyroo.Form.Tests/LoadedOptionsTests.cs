using System.Collections.Concurrent;
using System.Text.Json;
using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Trip
{
    public string Country { get; set; } = "FR";
    public string? City { get; set; }
    public List<string> Interests { get; set; } = [];
    public List<TripLeg> Legs { get; set; } = [];
}

public sealed class TripLeg
{
    public string Mode { get; set; } = "train";
    public string? Seat { get; set; }
}

// Options that are loaded: when the load runs, what is kept, and what a field does while it runs, when it fails and when what it holds is not offered any more.
public sealed class LoadedOptionsTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public LoadedOptionsTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // A server whose answers the test gives, or that answers at once.
    private sealed class Server(bool immediate = false)
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource<IReadOnlyList<FormOption<string>>>> _waiting = new();

        public List<string> Calls { get; } = [];
        public List<string> Cancelled { get; } = [];
        public Exception? Failure { get; set; }

        public static IReadOnlyList<FormOption<string>> Cities(string? country) => country switch
        {
            "FR" => [new("paris", "Paris"), new("lyon", "Lyon")],
            "IT" => [new("rome", "Rome"), new("lyon", "Lione")],
            _ => [],
        };

        public async ValueTask<IReadOnlyList<FormOption<string>>> Load(string? key, CancellationToken ct)
        {
            Calls.Add(key!);
            if (Failure is { } failure) throw failure;
            if (immediate) return Cities(key);
            var source = _waiting[key!] = new TaskCompletionSource<IReadOnlyList<FormOption<string>>>(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = ct.Register(() =>
            {
                lock (Cancelled) Cancelled.Add(key!);
                source.TrySetCanceled(ct);
            });
            return await source.Task;
        }

        public void Answer(string key) => _waiting[key].SetResult(Cities(key));

        public void Fail(string key) => _waiting[key].SetException(new HttpRequestException("down"));
    }

    private sealed class Handles
    {
        public FormField<Trip, string> Country = null!;
        public FormField<Trip, string?> City = null!;
        public FormField<Trip, IReadOnlyList<string>> Interests = null!;
    }

    private static (FormSchema<Trip> Schema, Handles H) Declare(Server server, Action<FormFieldBuilder<Trip, string?>>? city = null)
    {
        var h = new Handles();
        var schema = FormSchema.For<Trip>(s =>
        {
            h.Country = s.Field(m => m.Country, f => f.Options([new("FR", "France"), new("IT", "Italy")]));
            h.City = s.Field(m => m.City, f =>
            {
                f.OptionsAsync(async (c, ct) => (await server.Load(c.Get(h.Country), ct)).Select(o => new FormOption<string?>(o.Value, o.Label)).ToList()).DependsOn(h.Country);
                city?.Invoke(f);
            });
        });
        return (schema, h);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met.");
            await Task.Delay(5, Ct);
        }
    }

    [Fact]
    public async Task They_load_once_when_they_are_asked_for()
    {
        var server = new Server();
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip());
        Assert.Empty(server.Calls);

        Assert.Empty(form.GetOptions(h.City));
        Assert.True(form.IsLoadingOptions(h.City));
        var loaded = form.LoadOptionsAsync(Ct);
        Assert.False(loaded.IsCompleted);
        server.Answer("FR");
        await loaded;

        Assert.False(form.IsLoadingOptions(h.City));
        Assert.Equal(["Paris", "Lyon"], form.GetOptions(h.City).Select(o => o.Label));
        Assert.Equal(["FR"], server.Calls);
    }

    [Fact]
    public async Task Options_of_a_value_chosen_before_are_kept()
    {
        var server = new Server(immediate: true);
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip());
        await form.LoadOptionsAsync(Ct);

        form.Set(h.Country, "IT");
        Assert.Equal(["Rome", "Lione"], form.GetOptions(h.City).Select(o => o.Label));
        form.Set(h.Country, "FR");
        Assert.Equal(["Paris", "Lyon"], form.GetOptions(h.City).Select(o => o.Label));

        Assert.Equal(["FR", "IT"], server.Calls);
    }

    [Theory]
    [InlineData("paris", null)]
    [InlineData("lyon", "lyon")]
    public async Task A_choice_goes_when_the_new_options_do_not_offer_it_and_stays_otherwise(string before, string? after)
    {
        var server = new Server();
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip { City = before });
        form.Set(h.Country, "IT");
        Assert.Equal(before, form.Get(h.City));

        server.Answer("IT");
        await form.LoadOptionsAsync(Ct);

        Assert.Equal(after, form.Get(h.City));
    }

    [Fact]
    public async Task A_load_nobody_needs_any_more_is_cancelled_and_its_answer_ignored()
    {
        var server = new Server();
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip { City = "lyon" });
        _ = form.GetOptions(h.City);

        form.Set(h.Country, "IT");
        Assert.Equal(["FR"], server.Cancelled);
        server.Answer("IT");
        await form.LoadOptionsAsync(Ct);
        Assert.Equal(["Rome", "Lione"], form.GetOptions(h.City).Select(o => o.Label));

        _ = form.ReloadOptionsAsync(h.City);
        form.Dispose();
        Assert.Equal(["FR", "IT"], server.Cancelled);
    }

    [Fact]
    public async Task A_failure_keeps_the_choice_and_can_be_tried_again()
    {
        var server = new Server { Failure = new HttpRequestException("down") };
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip { City = "lyon" });
        await form.LoadOptionsAsync(Ct);

        Assert.IsType<HttpRequestException>(form.GetOptionsError(h.City));
        Assert.Equal("lyon", form.Get(h.City));
        // Nothing asks again by itself: a server that is down is not called on each render.
        _ = form.GetOptions(h.City);
        Assert.Single(server.Calls);

        server.Failure = null;
        var again = form.ReloadOptionsAsync(h.City);
        Assert.True(form.IsLoadingOptions(h.City));
        server.Answer("FR");
        await again;
        Assert.Null(form.GetOptionsError(h.City));
        Assert.Equal(2, form.GetOptions(h.City).Count);
    }

    [Fact]
    public async Task A_submission_waits_for_the_options_of_a_changed_value()
    {
        var server = new Server();
        var (schema, h) = Declare(server, city: f => f.Required());
        var model = new Trip { City = "paris" };
        var form = new FormController<Trip>(schema, model);
        form.Set(h.Country, "IT");

        var submitted = form.SubmitAsync((_, _) => Task.FromResult(true), model, Ct);
        Assert.False(submitted.IsCompleted);
        server.Answer("IT");

        Assert.False(await submitted);
        Assert.NotNull(form.GetError(h.City));
        Assert.Equal(("FR", "paris"), (model.Country, model.City));
    }

    [Fact]
    public async Task Rows_with_the_same_values_share_a_load_and_each_row_clears_its_own_choice()
    {
        var calls = new List<string>();
        FormListField<Trip, TripLeg> legs = null!;
        FormField<TripLeg, string> mode = null!;
        FormField<TripLeg, string?> seat = null!;
        var schema = FormSchema.For<Trip>(s => legs = s.List(m => m.Legs, row =>
        {
            mode = row.Field(l => l.Mode, f => f.Options([new("train", "Train"), new("plane", "Plane")]));
            seat = row.Field(l => l.Seat, f => f
                .OptionsAsync(async (r, _, ct) =>
                {
                    var key = r.Get(mode)!;
                    calls.Add(key);
                    await Task.Delay(5, ct);
                    return key == "train" ? [new("1", "First")] : (IReadOnlyList<FormOption<string?>>)[new("b", "Business")];
                })
                .DependsOnColumns(mode));
        }));
        var form = new FormController<Trip>(schema, new Trip { Legs = [new() { Seat = "1" }, new() { Seat = "1" }, new() { Mode = "plane", Seat = "b" }] });
        await form.LoadOptionsAsync(Ct);
        Assert.Equal(["plane", "train"], calls.Order());

        form.Rows(legs)[1].Set(mode, "plane");
        await form.LoadOptionsAsync(Ct);

        Assert.Equal(2, calls.Count);
        Assert.Equal(["1", null, "b"], form.Rows(legs).Select(r => r.Get(seat)));
    }

    [Fact]
    public async Task A_multiple_choice_keeps_what_is_still_offered()
    {
        var h = new Handles();
        var server = new Server(immediate: true);
        var schema = FormSchema.For<Trip>(s =>
        {
            h.Country = s.Field(m => m.Country);
            h.Interests = s.MultiSelect(m => m.Interests, (c, ct) => server.Load(c.Get(h.Country), ct), f => f.DependsOn(h.Country));
        });
        var form = new FormController<Trip>(schema, new Trip { Interests = ["paris", "lyon"] });
        await form.LoadOptionsAsync(Ct);

        form.Set(h.Country, "IT");

        Assert.Equal(["lyon"], form.Get(h.Interests));
    }

    [Fact]
    public async Task An_agent_waits_for_the_options_before_it_chooses()
    {
        var server = new Server();
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip());
        var city = form.Fields.Single(f => f.Key == "City");

        var early = city.TrySet(JsonSerializer.SerializeToElement("lyon"));
        Assert.Contains("still loading", early.Error);
        server.Answer("FR");
        await form.LoadOptionsAsync(Ct);

        Assert.True(city.TrySet(JsonSerializer.SerializeToElement("lyon")).Ok);
        Assert.Equal("lyon", form.Get(h.City));
    }

    [Fact]
    public async Task A_post_waits_for_the_options_it_chooses_from()
    {
        var server = new Server();
        var (schema, h) = Declare(server);
        var form = new FormController<Trip>(schema, new Trip());
        var bound = FormPostBinder.BindAsync(form.Engine, new FormPostData { Values = new Dictionary<string, string[]> { ["Country"] = ["IT"], ["City"] = ["rome"] } },
            System.Globalization.CultureInfo.InvariantCulture, Ct);
        await Until(() => server.Calls.Contains("IT"));
        Assert.False(bound.IsCompleted);

        server.Answer("IT");
        await bound;

        Assert.Equal(("IT", "rome"), (form.Get(h.Country), form.Get(h.City)));
    }

    [Fact]
    public async Task A_runtime_form_loads_the_same_way()
    {
        var city = new DynamicFieldSchema
        {
            Key = "city",
            Kind = FormFieldKind.Select,
            DependsOn = ["country"],
            OptionsLoader = async (f, ct) =>
            {
                await Task.Delay(1, ct);
                return Server.Cities(f.GetValue<string>("country")).Select(o => new FormOptionItem(o.Value, o.Label)).ToList();
            },
        };
        var form = new DynamicFormController(new DynamicFormSchema { Fields = [new DynamicFieldSchema { Key = "country", DefaultValue = "FR" }, city] });

        Assert.True(form.IsLoadingFieldOptions(city));
        await form.LoadOptionsAsync(Ct);

        Assert.Equal(["Paris", "Lyon"], form.GetFieldOptions(city).Select(o => o.Label));
        Assert.Null(form.GetFieldOptionsError(city));
        await form.ReloadFieldOptionsAsync(city);
        Assert.False(form.IsLoadingFieldOptions(city));
    }

    [Fact]
    public void A_select_says_that_it_loads_and_shows_its_value_once_the_options_are_there()
    {
        var server = new Server();
        var (schema, _) = Declare(server);
        var cut = Render<KlyFormEngine<Trip>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, new Trip { City = "lyon" }));

        Assert.Equal("true", cut.Find("[data-form-field=City]").GetAttribute("aria-busy"));
        Assert.Equal("Loading options…", cut.Find("[data-form-field=City] option[selected]").TextContent);
        Assert.Equal("lyon", cut.Find("[data-form-field=City] option[selected]").GetAttribute("value"));
        Assert.Equal("loading", cut.Find("[data-form-field=City] [data-slot=form-options-status]").GetAttribute("data-state"));
        server.Answer("FR");

        cut.WaitForAssertion(() => Assert.Equal("Lyon", cut.Find("[data-form-field=City] option[value=lyon]").TextContent));
        Assert.Null(cut.Find("[data-form-field=City]").GetAttribute("aria-busy"));
        Assert.Equal("ready", cut.Find("[data-form-field=City] [data-slot=form-options-status]").GetAttribute("data-state"));
        Assert.Equal(["FR"], server.Calls);
    }

    [Fact]
    public async Task A_failed_load_says_so_with_a_button_to_try_again()
    {
        var server = new Server();
        var (schema, _) = Declare(server, city: f => f.AsRadio());
        var cut = Render<KlyFormEngine<Trip>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, new Trip()));
        Assert.Contains("Loading options…", cut.Find("[data-slot=form-options-status]").TextContent);
        server.Fail("FR");
        cut.WaitForAssertion(() => Assert.Contains("The options could not be loaded.", cut.Find("[data-slot=form-options-status]").TextContent));
        Assert.DoesNotContain("down", cut.Markup);

        var retry = cut.Find("[data-slot=form-options-retry]").ClickAsync();
        server.Answer("FR");
        await retry;

        Assert.Empty(cut.FindAll("[data-slot=form-options-retry]"));
        Assert.Equal(2, cut.FindAll("[data-form-field=City] input[type=radio]").Count);
    }
}
