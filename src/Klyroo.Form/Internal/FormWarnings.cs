using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klyroo.Form.Internal;

/// <summary>Says in the log, in Development and once per mistake, what makes a form do nothing without an error, and how to fix it.</summary>
internal sealed class FormWarnings(ILoggerFactory? loggers, Func<string?> environment, Action<Action>? later = null)
{
    private readonly ConcurrentDictionary<string, byte> _said = new(StringComparer.Ordinal);

    /// <summary>Only in Development: elsewhere nothing is checked.</summary>
    public bool Enabled { get; } = loggers is not null && string.Equals(environment(), "Development", StringComparison.OrdinalIgnoreCase);

    public static FormWarnings Create(IServiceProvider services) => new(
        services.GetService<ILoggerFactory>(),
        () => Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));

    /// <summary>A form on a page without a render mode that has no name to post with: it shows, and nothing the user does reaches .NET.</summary>
    public void Static(string? title) => Say($"static|{title}",
        $"The form{(title is null ? "" : $" \"{title}\"")} does not react to the user: its page is rendered statically. Add @rendermode InteractiveServer (or InteractiveWebAssembly, InteractiveAuto) to the page, or give the form a FormName so that it posts to the server.");

    /// <summary>The user had typed in a form whose schema is a new instance on every render: the values are gone.</summary>
    public void Restarted(string component, string? title) => Say($"restarted|{component}|{title}",
        $"{component}{(title is null ? "" : $" \"{title}\"")} received a new Schema instance and started over: what the user typed is lost. The schema is built again on every render. "
        + "Keep it in a static readonly field instead of building it in the markup or in a property.");

    /// <summary>An overlay was opened: says so when, a moment later, it is still open and nothing has ever been there to show it. A provider that renders after the page that opened it has the time to come.</summary>
    public void ExpectProvider(string service, string provider, string consequence, Func<bool> unseen)
    {
        if (!Enabled) return;
        if (later is null) _ = LaterAsync(Check);
        else later(Check);

        void Check()
        {
            if (!unseen()) return;
            Say($"provider|{service}",
                $"{service} opened {consequence}, because no {provider} shares its services. Add <{provider} @rendermode=\"InteractiveServer\" /> to the layout, next to @Body, with the render mode of your pages, "
                + $"or <{provider} /> to the page that opens it. A provider without a render mode in a static layout has its own services.");
        }
    }

    private static async Task LaterAsync(Action check)
    {
        await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        check();
    }

    // Once per mistake, and never more than a page of them.
    private void Say(string key, string message)
    {
        if (_said.Count >= 50 || !_said.TryAdd(key, 0)) return;
        loggers!.CreateLogger("Klyroo.Form").LogWarning("{Message}", message);
    }
}
