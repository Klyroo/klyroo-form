using System.Globalization;
using System.Reflection;

namespace Klyroo.Form.Maui.Tests;

/// <summary>The tests read the English texts, and the controls follow the UI culture, which is the one of the machine that runs them: every test starts from the invariant one.</summary>
internal static class TestCulture
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void UseInvariantUiCulture()
    {
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}

/// <summary>The texts of the native views in the 12 locales of Klyroo.UI.</summary>
public class FormLocalesTests
{
    private static readonly string[] Codes = ["en", "fr", "de", "es", "it", "pt", "pt-BR", "nl", "ja", "zh-Hans", "ar", "ru"];

    private static void WithUiCulture(string name, Action body)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(name);
        try
        {
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void Every_locale_of_Klyroo_UI_has_a_complete_set()
    {
        Assert.Equal(Codes.Order(StringComparer.Ordinal), FormLocales.Tables.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["en", "fr", "de"], FormLocales.ReviewedCodes);
        foreach (var (code, texts) in FormLocales.Tables)
        {
            foreach (var property in typeof(FormTexts).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                IEnumerable<string> shown = property.GetValue(texts) switch
                {
                    string s => [s],
                    Func<int, string> f => [f(0), f(1), f(2), f(5), f(21), f(1500)],
                    Func<string, string> f => [f("Office")],
                    Func<string, string, string> f => [f("Office", "A")],
                    Func<int, int, string> f => [f(1, 1), f(2, 12), f(1500, 20000)],
                    Func<string, string, int, string, string> f => [f("SKU", "Lines", 2, "Required")],
                    FormMessages messages => [messages.Required],
                    _ => throw new InvalidOperationException($"{property.Name} has an unexpected type."),
                };
                Assert.All(shown, s => Assert.False(string.IsNullOrWhiteSpace(s), $"{code}.{property.Name}"));
            }
            if (code == "en") continue;
            // A translated set does not fall back to the English text, the native texts included.
            Assert.NotEqual(FormLocales.En.Submit, texts.Submit);
            Assert.NotEqual(FormLocales.En.LeavePage, texts.LeavePage);
            Assert.NotEqual(FormLocales.En.StayOnPage, texts.StayOnPage);
            Assert.NotEqual(FormLocales.En.UnsavedChanges, texts.UnsavedChanges);
            Assert.Same(FormMessageLocales.Tables[code], texts.Messages);
        }
    }

    [Theory]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("ar-MA", "ar")]
    [InlineData("en-GB", "en")]
    [InlineData("sv-SE", "en")]
    [InlineData("", "en")]
    public void A_culture_gets_the_set_of_its_language(string culture, string code) =>
        Assert.Same(FormLocales.Tables[code], FormLocales.Resolve(new CultureInfo(culture)));
}
