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

    private static (BunitContext Context, LogLines Log) Start(bool interactive, string environment = "Development")
    {
        var log = new LogLines();
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new FormWarnings(log, () => environment, TimeSpan.FromMilliseconds(20)));
        context.Services.AddKlyrooForm();
        context.SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        return (context, log);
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

    private static readonly TimeSpan Longer = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task A_form_on_a_static_page_is_said_once()
    {
        var (context, log) = Start(interactive: false);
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
        var (context, log) = Start(interactive: false);
        await using var _ = context;
        context.Render<KlyFormEngine<Lead>>(p => { p.SetAssignedRenderMode(RenderMode.InteractiveServer); p.Add(f => f.Schema, Schema); });
        Assert.Empty(log.Lines);

        var (live, liveLog) = Start(interactive: true);
        await using var __ = live;
        live.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        Assert.Empty(liveLog.Lines);
    }

    [Fact]
    public async Task A_schema_built_on_every_render_is_said_when_it_drops_what_the_user_typed()
    {
        var (context, log) = Start(interactive: true);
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
        var (context, log) = Start(interactive: true);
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
        var (context, log) = Start(interactive: true);
        await using var _ = context;
        var typed = context.Services.GetRequiredService<FormService>().CreateFormAsync(Schema);
        var dynamic = context.Services.GetRequiredService<DynamicFormService>().CreateFormAsync(new DynamicFormSchema { Fields = [] });
        await Task.Delay(Longer, Xunit.TestContext.Current.CancellationToken);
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
        var (context, log) = Start(interactive: true);
        await using var _ = context;
        var forms = context.Services.GetRequiredService<FormService>();
        var open = forms.CreateFormAsync(Schema);
        context.Render<KlyFormProvider>();
        await context.DisposeComponentsAsync();
        Assert.False(open.IsCompleted);
        await Task.Delay(Longer, Xunit.TestContext.Current.CancellationToken);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task Nothing_is_said_outside_Development()
    {
        var (context, log) = Start(interactive: false, environment: "Production");
        await using var _ = context;
        context.Render<KlyFormEngine<Lead>>(p => p.Add(f => f.Schema, Schema));
        var open = context.Services.GetRequiredService<FormService>().CreateFormAsync(Schema);
        await Task.Delay(Longer, Xunit.TestContext.Current.CancellationToken);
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
}
