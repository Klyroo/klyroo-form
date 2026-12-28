using System.Collections.Concurrent;
using System.Globalization;

namespace Klyroo.Form.Maui;

/// <summary>
/// The built-in texts of the native views of Klyroo.Form, one set per locale of Klyroo.UI: the sets of the Blazor package (<c>Klyroo.Form.FormLocales</c>), with the
/// texts only the native views have. Until your app sets <see cref="FormTexts.Current"/>, the views use the set of the UI culture of the app
/// (<see cref="CultureInfo.CurrentUICulture"/>, which <c>KlyCulture.Set</c> of Klyroo.UI.Maui changes), picked by <see cref="Resolve"/>.
/// </summary>
public static partial class FormLocales
{
    private static IReadOnlyDictionary<string, FormTexts>? _tables;
    private static readonly ConcurrentDictionary<string, FormTexts> Resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every set by locale code: the codes of the locales of Klyroo.UI.</summary>
    public static IReadOnlyDictionary<string, FormTexts> Tables => _tables ??= new Dictionary<string, FormTexts>(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = En,
        ["fr"] = Fr,
        ["de"] = De,
        ["es"] = Es,
        ["it"] = It,
        ["pt"] = Pt,
        ["pt-BR"] = PtBr,
        ["nl"] = Nl,
        ["ja"] = Ja,
        ["zh-Hans"] = ZhCn,
        ["ar"] = Ar,
        ["ru"] = Ru,
    };

    /// <summary>The codes whose texts were reviewed by a native speaker. The other sets are drafts waiting for review.</summary>
    public static IReadOnlyList<string> ReviewedCodes { get; } = (string[])["en", "fr", "de"];

    /// <summary>English.</summary>
    public static FormTexts En { get; } = new();

    /// <summary>The set of a culture: the set of its code ("pt-BR"), else of its parent languages ("zh-CN" gets "zh-Hans", "pt-PT" gets "pt"), else English.</summary>
    /// <param name="culture">The culture. The UI culture of the current thread when <see langword="null"/>.</param>
    /// <returns>The texts of the culture.</returns>
    public static FormTexts Resolve(CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentUICulture;
        return Resolved.GetOrAdd(culture.Name, static (_, c) => Tables[CodeOf(c)], culture);
    }

    /// <summary>The code of the set a culture gets: its own code or the first of its parents that has a set, else <c>en</c>.</summary>
    internal static string CodeOf(CultureInfo culture)
    {
        for (var current = culture; current.Name.Length > 0; current = current.Parent)
        {
            foreach (var key in Tables.Keys)
            {
                if (string.Equals(key, current.Name, StringComparison.OrdinalIgnoreCase)) return key;
            }
        }
        return "en";
    }

    // Russian plural forms: one (1, 21, 31...), few (2-4, 22-24...), many (the rest, 11-14 included).
    internal static string RussianPlural(int n, string one, string few, string many) => FormMessageLocales.RussianPlural(n, one, few, many);
}
