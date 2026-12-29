using Bunit;
using Klyroo.Form.Dynamic;
using Klyroo.Form.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Klyroo.Form.Tests;

/// <summary>What the log tells a developer about a mistake that renders without an error.</summary>
public class FormWarningsTests
{
    private sealed class LogLines : ILoggerFactory, ILogger
    {
        public List<string> Lines { get; } = [];
        public void AddProvider(ILoggerProvider provider) { }
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add($"{logLevel}: {formatter(state, exception)}");
        }
    }

    /// <summary>The checks the library does a moment later. They run when the test says so, never by the clock: how busy the machine is changes nothing.</summary>
    private sealed class Checks
    {
        private readonly List<Action> _waiting = [];
        public void Add(Action check) => _waiting.Add(check);

        /// <summary>Runs the checks that wait, and says how many there were.</summary>
        public int Run()
        {
            var checks = _waiting.ToArray();
            _waiting.Clear();
            foreach (var check in checks) check();
            return checks.Length;
        }
    }

    private static (BunitContext Context, LogLines Log, Checks Checks) Start(bool interactive, string environment = "Development")
    {
        var log = new LogLines();
        var checks = new Checks();
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new FormWarnings(log, () => environment, checks.Add));
        context.Services.AddKlyrooForm();
        context.SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        return (context, log, checks);
    }

    private sealed class Lead
    {
        public string Name { get; set; } = "";
    }

    private static FormSchema<Lead> NewSchema() => FormSchema.For<Lead>(s =>
    {
        s.Title = "Lead";
        s.Field(c => c.Name);
    });

    private static readonly FormSchema<Lead> Schema = NewSchema();

    [Fact]
    public async Task A_form_on_a_static_page_is_said_once()
    {
        var (context, log, _) = Start(interactive: false);
        await using var _ = context;
        for (var i = 0; i < 2; i++) context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        var line = Assert.Single(log.Lines);
        Assert.StartsWith("Warning: The form \"Lead\" does not react to the user", line);
        Assert.Contains("@rendermode InteractiveServer", line);
        Assert.Contains("FormName", line);
    }

    [Fact]
    public async Task A_form_that_posts_is_prerendered_or_is_live_says_nothing()
    {
        var (context, log, _) = Start(interactive: false);
        await using var _ = context;
        context.Render<KlyFormEngine<Lead>>(p => { p.SetAssignedRenderMode(RenderMode.InteractiveServer); p.Add(f => f.Schema, Schema); });
        Assert.Empty(log.Lines);

        var (live, liveLog, _) = Start(interactive: true);
        await using var __ = live;
        live.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        Assert.Empty(liveLog.Lines);
    }

    [Fact]
    public async Task A_schema_built_on_every_render_is_said_when_it_drops_what_the_user_typed()
    {
        var (context, log, _) = Start(interactive: true);
        await using var _ = context;
        var cut = context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, NewSchema()));
        cut.Render(p => p.Add(f => f.Schema, NewSchema()));
        Assert.Empty(log.Lines);
        cut.Find("input").Input("Ada");
        cut.Render(p => p.Add(f => f.Schema, NewSchema()));
        Assert.StartsWith("Warning: KlyFormEngine \"Lead\" received a new Schema instance and started over", Assert.Single(log.Lines));
    }

    [Fact]
    public async Task Another_schema_after_renders_with_the_same_one_says_nothing()
    {
        var (context, log, _) = Start(interactive: true);
        await using var _ = context;
        var cut = context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        cut.Render(p => p.Add(f => f.Schema, Schema));
        cut.Find("input").Input("Ada");
        cut.Render(p => p.Add(f => f.Schema, NewSchema()));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task A_form_opened_without_a_provider_is_said()
    {
        var (context, log, checks) = Start(interactive: true);
        await using var _ = context;
        var typed = context.Services.GetRequiredService<FormService>().CreateFormAsync(Schema);
        var dynamic = context.Services.GetRequiredService<DynamicFormService>().CreateFormAsync(new DynamicFormSchema { Fields = [] });
        Assert.Equal(2, checks.Run());
        Assert.False(typed.IsCompleted || dynamic.IsCompleted);
        lock (log.Lines)
        {
            Assert.Equal(2, log.Lines.Count);
            Assert.All(log.Lines, line => Assert.Contains("<KlyFormProvider @rendermode=\"InteractiveServer\" />", line));
            Assert.Contains(log.Lines, line => line.StartsWith("Warning: FormService opened a form that nothing shows", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_provider_that_comes_after_the_form_or_leaves_with_it_open_says_nothing()
    {
        var (context, log, checks) = Start(interactive: true);
        await using var _ = context;
        var forms = context.Services.GetRequiredService<FormService>();
        var open = forms.CreateFormAsync(Schema);
        context.Render<KlyFormProvider>();
        await context.DisposeComponentsAsync();
        Assert.False(open.IsCompleted);
        Assert.Equal(1, checks.Run());
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task Nothing_is_said_outside_Development()
    {
        var (context, log, checks) = Start(interactive: false, environment: "Production");
        await using var _ = context;
        context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        var open = context.Services.GetRequiredService<FormService>().CreateFormAsync(Schema);
        Assert.Equal(0, checks.Run());
        Assert.False(open.IsCompleted);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task A_missing_registration_names_the_call()
    {
        await using var context = new BunitContext();
        context.SetRendererInfo(new RendererInfo("Static", false));
        Assert.Contains("AddKlyrooForm()", Assert.Throws<InvalidOperationException>(() => context.Render<KlyFormProvider>()).Message);
        Assert.Contains("AddKlyrooForm()", Assert.Throws<InvalidOperationException>(() => context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema))).Message);
    }

    [Fact]
    public async Task Without_a_test_in_charge_the_check_comes_by_itself()
    {
        var log = new LogLines();
        new FormWarnings(log, () => "Development").ExpectProvider("FormService", "Provider", "something", () => true);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Xunit.TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        while (true)
        {
            lock (log.Lines) if (log.Lines.Count > 0) break;
            await Task.Delay(20, limit.Token);
        }
        Assert.Contains("FormService opened something", Assert.Single(log.Lines));
    }
}
