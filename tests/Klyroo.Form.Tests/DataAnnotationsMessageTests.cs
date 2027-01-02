using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Xunit;

namespace Klyroo.Form.Tests;

public static class ResourceTexts
{
    private static bool French => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";

    public static string Title => French ? "Titre" : "Title";

    public static string TooShort => French ? "{0} est trop court" : "{0} is too short";

    public static string Differs => French ? "{0} diffère" : "{0} differs";

    public static string Needed => French ? "{0} est requis" : "{0} is required";
}

public sealed class Localized
{
    [Display(ResourceType = typeof(ResourceTexts), Name = nameof(ResourceTexts.Title))]
    [MinLength(5, ErrorMessageResourceType = typeof(ResourceTexts), ErrorMessageResourceName = nameof(ResourceTexts.TooShort))]
    public string? Code { get; set; }

    public string? Other { get; set; }

    [Compare(nameof(Other), ErrorMessageResourceType = typeof(ResourceTexts), ErrorMessageResourceName = nameof(ResourceTexts.Differs))]
    public string? Confirm { get; set; }

    [Required(ErrorMessageResourceType = typeof(ResourceTexts), ErrorMessageResourceName = nameof(ResourceTexts.Needed))]
    public string Must { get; set; } = "";
}

public sealed class Ranged
{
    [StringLength(10, MinimumLength = 5)]
    public string? Text { get; set; }

    [Range(18, 65)]
    public int Inclusive { get; set; } = 30;

    [Range(typeof(decimal), "1", "5")]
    public decimal Typed { get; set; } = 2;

    [Range(1, 5, MinimumIsExclusive = true)]
    public int Exclusive { get; set; } = 2;

    [Range(1, 5, ErrorMessage = "Custom range")]
    public int Custom { get; set; } = 2;
}

// One member per message of the form an attribute can give.
public sealed class Attributed
{
    [EmailAddress]
    public string? Email { get; set; }

    [Phone]
    public string? Phone { get; set; }

    [Url]
    public string? Url { get; set; }

    [CreditCard]
    public string? Card { get; set; }

    [RegularExpression("[A-Z]{3}")]
    public string? Code { get; set; }

    [AllowedValues("a", "b")]
    public string? Letter { get; set; }

    [FileExtensions(Extensions = "png,jpg")]
    public string? Picture { get; set; }

    [MinLength(3)]
    public string? Min { get; set; }

    [Length(3, 5)]
    public string? Between { get; set; }

    [MinLength(2)]
    public List<string>? Few { get; set; }

    [MaxLength(1)]
    public List<string>? Many { get; set; }

    [Range(typeof(decimal), "0.01", "99.5")]
    public decimal? Price { get; set; }

    [Range(0.0, 1.5, MinimumIsExclusive = true, MaximumIsExclusive = true)]
    public double? Ratio { get; set; }

    [Range(typeof(DateTime), "2026-01-01", "2026-12-31")]
    public DateTime? Day { get; set; }

    [Compare(nameof(Email))]
    public string? Repeat { get; set; }
}

public sealed class DataAnnotationsMessageTests
{
    public static TheoryData<string, object, Func<FormMessages, string>> Refused => new()
    {
        { "Email", "ada", m => m.InvalidEmail },
        { "Phone", "abc", m => m.InvalidPhone },
        { "Url", "example.com", m => m.InvalidUrl },
        { "Card", "1234", m => m.InvalidCreditCard },
        { "Code", "ab", m => m.InvalidFormat },
        { "Letter", "c", m => m.InvalidValue },
        { "Picture", "a.gif", m => m.FileTypeNotAllowed("a.gif", "png,jpg") },
        { "Min", "ab", m => m.MinLength(3) },
        { "Between", "ab", m => m.MinLength(3) },
        { "Between", "abcdef", m => m.MaxLength(5) },
        { "Few", new List<string> { "a" }, m => m.MinItems(2) },
        { "Many", new List<string> { "a", "b" }, m => m.MaxItems(1) },
        { "Price", 0d, m => m.MinValue("0.01") },
        { "Price", 100d, m => m.MaxValue("99.5") },
        { "Ratio", 0d, m => m.GreaterThan("0") },
        { "Ratio", 1.5, m => m.LessThan("1.5") },
        { "Repeat", "b@example.com", m => m.MustMatch("Email") },
    };

    [Theory]
    [MemberData(nameof(Refused), DisableDiscoveryEnumeration = true)]
    public void An_attribute_without_a_message_shows_the_one_of_the_form_in_the_language_of_the_form(string key, object value, Func<FormMessages, string> expected)
    {
        var controller = new FormController<Attributed>(FormSchema.For<Attributed>(s => s.FromDataAnnotations()));
        controller.SetRaw(key, value);
        Assert.False(controller.Validate());
        Assert.Equal(expected(FormMessages.Default), controller.ErrorOf(key));

        controller.Messages = FormMessageLocales.De;
        Assert.Equal(expected(FormMessageLocales.De), controller.ErrorOf(key));
    }

    [Fact]
    public void A_range_of_dates_keeps_the_message_of_the_attribute()
    {
        var controller = new FormController<Attributed>(FormSchema.For<Attributed>(s => s.FromDataAnnotations()), new Attributed { Day = new DateTime(2025, 1, 1) });
        Assert.False(controller.Validate());
        Assert.StartsWith("The field Day must be between", controller.ErrorOf("Day"));
    }

    [Fact]
    public void The_message_of_compare_names_the_other_field_by_the_label_a_person_sees()
    {
        var controller = new FormController<Attributed>(FormSchema.For<Attributed>(s =>
        {
            s.UseDataAnnotations();
            s.Field(m => m.Repeat);
            s.Field(m => m.Email, f => f.Label("Work address"));
        }));
        controller.SetRaw("Repeat", "b@example.com");
        controller.Validate();
        Assert.Equal(FormMessages.Default.MustMatch("Work address"), controller.ErrorOf("Repeat"));
    }

    [Fact]
    public void Every_locale_has_its_own_messages_for_the_attributes()
    {
        static string[] All(FormMessages m) =>
        [
            m.MinLength(1), m.MinLength(8), m.MinItems(1), m.MinItems(2), m.MaxItems(1), m.MaxItems(5), m.GreaterThan("0.5"), m.LessThan("0.5"),
            m.InvalidFormat, m.InvalidEmail, m.InvalidPhone, m.InvalidUrl, m.InvalidCreditCard, m.MustMatch("Password"),
        ];
        var english = All(FormMessages.Default);
        foreach (var (code, messages) in FormMessageLocales.Tables)
        {
            var texts = All(messages);
            Assert.Contains("8", texts[1], StringComparison.Ordinal);
            Assert.Contains("2", texts[3], StringComparison.Ordinal);
            Assert.Contains("5", texts[5], StringComparison.Ordinal);
            Assert.Contains("Password", texts[^1], StringComparison.Ordinal);
            if (code == "en") continue;
            for (var i = 0; i < texts.Length; i++) Assert.True(texts[i] != english[i] && texts[i].Length > 0, $"{code}: {texts[i]}");
        }
        Assert.Contains("0,5", FormMessageLocales.Fr.GreaterThan("0.5"), StringComparison.Ordinal);
    }

    private static T InCulture<T>(string name, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void Attribute_messages_follow_the_culture_of_the_validation_not_the_one_that_built_the_form()
    {
        var form = InCulture("en", () => FormSchema.For<Localized>(s => s.FromDataAnnotations()));
        var controller = new FormController<Localized>(form);
        controller.SetRaw("Code", "ab");
        controller.SetRaw("Other", "x");
        controller.SetRaw("Confirm", "y");

        Assert.Equal("Title is too short", InCulture("en", () => { controller.Validate(); return controller.ErrorOf("Code"); }));
        Assert.Equal("Titre est trop court", InCulture("fr", () => { controller.Validate(); return controller.ErrorOf("Code"); }));
        Assert.Equal("Confirm differs", InCulture("en", () => { controller.Validate(); return controller.ErrorOf("Confirm"); }));
        Assert.Equal("Confirm diffère", InCulture("fr", () => { controller.Validate(); return controller.ErrorOf("Confirm"); }));
    }

    [Fact]
    public void A_required_message_and_the_labels_are_fixed_when_the_form_is_built()
    {
        var form = InCulture("fr", () => FormSchema.For<Localized>(s => s.FromDataAnnotations()));
        Assert.Equal("Titre", form.Node("Code").Label);
        Assert.Equal("Must est requis", form.Node("Must").RequiredMessage);
        var controller = new FormController<Localized>(form);
        Assert.Equal("Must est requis", InCulture("en", () => { controller.Validate(); return controller.ErrorOf("Must"); }));
    }

    [Fact]
    public void Documented_mapping_of_range_and_string_length()
    {
        var form = FormSchema.For<Ranged>(s => s.FromDataAnnotations());

        var text = form.Node("Text");
        Assert.Equal(10, text.MaxLength);
        Assert.Contains(text.Validators!, v => v.Key == "stringLength");

        var inclusive = form.Node("Inclusive");
        Assert.Equal(18, inclusive.Min);
        Assert.Equal(65, inclusive.Max);
        Assert.Null(inclusive.Validators?.FirstOrDefault(v => v.Key == "Range"));

        foreach (var name in new[] { nameof(Ranged.Typed), nameof(Ranged.Exclusive), nameof(Ranged.Custom) })
        {
            var field = form.Node(name);
            Assert.NotEqual(1, field.Min);
            Assert.NotEqual(5, field.Max);
            Assert.Contains(field.Validators!, v => v.Key == "Range");
        }
        Assert.Equal("Custom range", form.Node("Custom").Validators!.Single(v => v.Key == "Range").Message);

        var controller = new FormController<Ranged>(form);
        controller.SetRaw("Text", "ab");
        controller.Validate();
        Assert.Equal(FormMessages.Default.MinLength(5), controller.ErrorOf("Text"));
    }
}
