using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Xunit;

namespace Klyroo.Form.Tests;

// Runs a model through System.ComponentModel.DataAnnotations.Validator (what ASP.NET Core MVC and the DataAnnotationsValidator of Blazor run) and through a Klyroo
// form built with FromDataAnnotations, and compares what each reports: valid or not, on which members, with which message.
internal static class Parity
{
    public sealed record Error(string Member, string Message)
    {
        public override string ToString() => $"[{Member}] {Message}";
    }

    // Validator.TryValidateObject with every property, as DataAnnotationsValidator does on submit. A result that names no member is reported on "".
    public static List<Error> Validator(object model, IServiceProvider? services = null)
    {
        var results = new List<ValidationResult>();
        System.ComponentModel.DataAnnotations.Validator.TryValidateObject(model, new ValidationContext(model, services, null), results, validateAllProperties: true);
        return results
            .SelectMany(r => r.MemberNames.Any() ? r.MemberNames.Select(m => new Error(m, r.ErrorMessage ?? "")) : [new Error("", r.ErrorMessage ?? "")])
            .ToList();
    }

    // The errors of a submit of a form built from the model, and loaded with it. A form-level error is reported on "".
    public static async Task<List<Error>> Klyroo<TModel>(TModel model, Func<FormSchemaBuilder<TModel>, FormSchemaBuilder<TModel>>? declare = null, IServiceProvider? services = null)
        where TModel : class
    {
        var schema = FormSchema.For<TModel>(s => (declare ?? (b => b.FromDataAnnotations()))(s));
        var controller = new FormController<TModel>(schema, model) { Services = services };
        await controller.SubmitAsync();
        return controller.Errors.Select(e => new Error(e.Key == FormEngine.FormErrorKey ? "" : e.Key, e.Value)).ToList();
    }

    // Same verdict on the same members. Klyroo shows one message per field, Validator every failing attribute of a member.
    public static void SameOutcome(List<Error> validator, List<Error> klyroo)
    {
        Assert.Equal(validator.Count == 0, klyroo.Count == 0);
        Assert.Equal(validator.Select(e => e.Member).Distinct().Order(), klyroo.Select(e => e.Member).Distinct().Order());
    }

    // Same verdict, same members, and the message Klyroo shows for a member is one Validator gives for it.
    public static void Same(List<Error> validator, List<Error> klyroo)
    {
        SameOutcome(validator, klyroo);
        foreach (var error in klyroo)
        {
            Assert.Contains(error.Message, validator.Where(e => e.Member == error.Member).Select(e => e.Message));
        }
    }
}

public sealed class DataAnnotationsParityTests
{
    public sealed class RequiredBool
    {
        [Required]
        public bool Accept { get; set; }
    }

    public sealed class RequiredNullableBool
    {
        [Required]
        public bool? Accept { get; set; }
    }

    public sealed class MustBeChecked
    {
        [Range(typeof(bool), "true", "true")]
        public bool Accept { get; set; }
    }

    public sealed class AllowEmpty
    {
        [Required(AllowEmptyStrings = true)]
        public string Name { get; set; } = "";

        [Required(AllowEmptyStrings = true)]
        public string? Note { get; set; } = "kept";
    }

    public sealed class RequiredText
    {
        [Required]
        public string Name { get; set; } = "Ada";

        [Required]
        public string? Nick { get; set; } = "ada";

        [Required]
        public int? Age { get; set; } = 36;
    }

    public sealed class Tags
    {
        [Required]
        public List<string> Topics { get; set; } = [];

        [MinLength(1)]
        public List<string> Picks { get; set; } = ["a"];

        [MaxLength(2)]
        public string[] Codes { get; set; } = [];

        [Length(1, 3)]
        public IReadOnlyList<string> Keys { get; set; } = ["a"];
    }

    public static class CompareTexts
    {
        public static string Mismatch => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "{0} et {1} diffèrent" : "{0} and {1} differ";
    }

    public sealed class Passwords
    {
        [Display(Name = "New password")]
        public string? Secret { get; set; } = "abc";

        [Compare(nameof(Secret)), Display(Name = "Confirm password")]
        public string? Confirm { get; set; } = "abc";

        [Compare(nameof(Secret), ErrorMessage = "{0} must equal {1}")]
        public string? Again { get; set; } = "abc";

        [Compare(nameof(Secret), ErrorMessageResourceType = typeof(CompareTexts), ErrorMessageResourceName = nameof(CompareTexts.Mismatch))]
        public string? Repeat { get; set; } = "abc";

        public string? Plain { get; set; } = "abc";

        [Compare(nameof(Plain))]
        public string? Echo { get; set; } = "abc";
    }

    // Uses what Validator gives an attribute: the display name, the member name and the object.
    public sealed class NotSameAsAttribute(string other) : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            var otherValue = validationContext.ObjectType.GetProperty(other)!.GetValue(validationContext.ObjectInstance);
            return Equals(value, otherValue)
                ? new ValidationResult($"{validationContext.DisplayName} ({validationContext.MemberName}) must differ from {other}", [validationContext.MemberName!])
                : ValidationResult.Success;
        }
    }

    // Puts its error on another member.
    public sealed class BlameAttribute(string member) : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
            value is "bad" ? new ValidationResult("Blamed", [member]) : ValidationResult.Success;
    }

    // Names no member.
    public sealed class NamelessAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
            value is "bad" ? new ValidationResult("Nameless") : ValidationResult.Success;
    }

    public sealed class ClassCheckAttribute : ValidationAttribute
    {
        public override bool IsValid(object? value) => value is not Booking { Guests: 13 };

        public override string FormatErrorMessage(string name) => $"{name}: not 13";
    }

    [ClassCheck]
    public sealed class Booking : IValidatableObject
    {
        [Display(Name = "Login name")]
        [NotSameAs(nameof(Email))]
        public string? Login { get; set; } = "ada";

        public string? Email { get; set; } = "ada@example.com";

        [Blame(nameof(Email))]
        public string? Code { get; set; } = "ok";

        [Nameless]
        public string? Tag { get; set; } = "ok";

        public int Guests { get; set; } = 2;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Guests > 10) yield return new ValidationResult($"Too many guests for {validationContext.DisplayName}", [nameof(Guests)]);
            if (Guests < 0) yield return new ValidationResult("Negative");
        }
    }

    public sealed class Profile
    {
        [Required, StringLength(10, MinimumLength = 2)]
        public string Name { get; set; } = "Ada";

        [EmailAddress]
        public string WorkEmail { get; set; } = "ada@example.com";

        [EmailAddress]
        public string? HomeEmail { get; set; }

        [Url]
        public string? Site { get; set; }

        [Phone]
        public string? Mobile { get; set; }

        [MinLength(3)]
        public string Code { get; set; } = "abc";

        [MaxLength(4)]
        public string? Short { get; set; }

        [RegularExpression("^[A-Z]+$")]
        public string? Letters { get; set; }

        [Range(18, 65), Display(Name = "Age in years")]
        public int Age { get; set; } = 30;

        [Range(1, 5)]
        public double Score { get; set; } = 3;

        [Range(0.5, 2.5)]
        public decimal Factor { get; set; } = 1m;

        [Range(typeof(decimal), "1.5", "10.5", ParseLimitsInInvariantCulture = true)]
        public decimal Price { get; set; } = 2m;

        [Range(typeof(decimal), "1.5", "10.5", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
        public string PriceText { get; set; } = "2.5";

        [Range(1, 5, MinimumIsExclusive = true)]
        public int Exclusive { get; set; } = 2;

        public string? Secret { get; set; } = "x";

        [Compare(nameof(Secret))]
        public string Confirm { get; set; } = "x";
    }

    // What the services of the ValidationContext give.
    public sealed class Clock
    {
        public DateOnly Today { get; init; } = new(2027, 1, 1);
    }

    public sealed class NotInThePastAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            var clock = (Clock?)validationContext.GetService(typeof(Clock));
            if (clock is null) return new ValidationResult("No clock", [validationContext.MemberName!]);
            return value is DateOnly day && day < clock.Today ? new ValidationResult($"{validationContext.DisplayName} is in the past", [validationContext.MemberName!]) : null;
        }
    }

    public sealed class Trip : IValidatableObject
    {
        [NotInThePast]
        public DateOnly Start { get; set; } = new(2027, 6, 1);

        public int Nights { get; set; } = 3;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var clock = (Clock?)validationContext.GetService(typeof(Clock));
            if (clock is null) yield return new ValidationResult("No clock");
            else if (Start.AddDays(Nights) > clock.Today.AddYears(1)) yield return new ValidationResult("Too far ahead", [nameof(Nights)]);
        }
    }

    private sealed class Services(object service) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == service.GetType() ? service : null;
    }

    private static Func<FormSchemaBuilder<TModel>, FormSchemaBuilder<TModel>> AsValidator<TModel>() where TModel : class =>
        s => s.FromDataAnnotations(o =>
        {
            o.AttributeMessages = true;
            o.ValidateEmptyText = true;
        });

    // With both options, the form reports what Validator reports, message for message.
    private static async Task CheckAsValidator<TModel>(TModel model) where TModel : class =>
        Parity.Same(Parity.Validator(model), await Parity.Klyroo(model, AsValidator<TModel>()));

    private static async Task Check<TModel>(TModel model, bool messages = true) where TModel : class
    {
        var validator = Parity.Validator(model);
        var klyroo = await Parity.Klyroo(model);
        if (messages) Parity.Same(validator, klyroo);
        else Parity.SameOutcome(validator, klyroo);
    }

    [Fact]
    public async Task Required_on_a_bool_is_always_met_since_a_bool_is_never_null()
    {
        await Check(new RequiredBool { Accept = false });
        await Check(new RequiredBool { Accept = true });
        Assert.False(FormSchema.For<RequiredBool>(s => s.FromDataAnnotations()).Node("Accept").Required);
    }

    [Fact]
    public async Task Required_on_a_nullable_bool_refuses_null_and_accepts_false()
    {
        var validator = Parity.Validator(new RequiredNullableBool());
        var klyroo = await Parity.Klyroo(new RequiredNullableBool());
        Parity.SameOutcome(validator, klyroo);
        Assert.Equal(FormMessages.Default.Required, Assert.Single(klyroo).Message);

        await Check(new RequiredNullableBool { Accept = false });
        await Check(new RequiredNullableBool { Accept = true });
    }

    [Fact]
    public async Task A_box_that_must_be_checked_is_a_range_of_true_to_true()
    {
        await Check(new MustBeChecked { Accept = false }, messages: false);
        await CheckAsValidator(new MustBeChecked { Accept = false });
        Assert.Equal(FormMessages.Default.Required, Assert.Single(await Parity.Klyroo(new MustBeChecked { Accept = false })).Message);
        await Check(new MustBeChecked { Accept = true });
    }

    [Fact]
    public async Task Required_with_allow_empty_strings_refuses_null_only()
    {
        await Check(new AllowEmpty());
        await Check(new AllowEmpty { Name = "   " });
        await Check(new AllowEmpty { Note = null }, messages: false);
    }

    [Fact]
    public async Task An_empty_text_is_null_for_a_nullable_string_as_in_model_binding_unless_null_when_empty_is_false()
    {
        // Documented difference: the form writes null into a string? for an empty input (ASP.NET Core model binding does the same), so the attribute sees null.
        var model = new AllowEmpty { Note = "" };
        Assert.Empty(Parity.Validator(model));
        Assert.Equal("Note", Assert.Single(await Parity.Klyroo(model)).Member);

        var kept = await Parity.Klyroo(new AllowEmpty { Note = "" }, s =>
        {
            s.Field(m => m.Name);
            s.Field(m => m.Note, f => f.NullWhenEmpty(false));
            return s.UseDataAnnotations();
        });
        Assert.Empty(kept);
    }

    [Fact]
    public async Task Required_refuses_null_empty_and_blank_text_and_a_missing_number()
    {
        await Check(new RequiredText());
        foreach (var blank in new[] { "", "   ", "\t" })
        {
            await Check(new RequiredText { Name = blank }, messages: false);
            await Check(new RequiredText { Nick = blank }, messages: false);
        }
        await Check(new RequiredText { Nick = null }, messages: false);
        await Check(new RequiredText { Age = null }, messages: false);
    }

    [Fact]
    public async Task Length_attributes_count_the_items_of_a_list_and_an_empty_list_is_one_they_check()
    {
        await Check(new Tags());
        foreach (var tags in new[] { new Tags { Picks = [] }, new Tags { Codes = ["a", "b", "c"] }, new Tags { Keys = [] }, new Tags { Keys = ["a", "b", "c", "d"] } })
        {
            await Check(tags, messages: false);
            await CheckAsValidator(tags);
        }
        Assert.False(FormSchema.For<Tags>(s => s.FromDataAnnotations()).Node("Topics").Required);
    }

    [Fact]
    public async Task Compare_names_the_other_member_by_its_display_name()
    {
        await Check(new Passwords());
        foreach (var passwords in new[] { new Passwords { Confirm = "abd" }, new Passwords { Again = "abd" }, new Passwords { Repeat = "abd" }, new Passwords { Echo = "abd" } })
        {
            await Check(passwords, messages: false);
            await CheckAsValidator(passwords);
        }
        Assert.Equal("'Confirm password' and 'New password' do not match.",
            (await Parity.Klyroo(new Passwords { Confirm = "x" }, AsValidator<Passwords>())).Single().Message);
        Assert.Equal(FormMessages.Default.MustMatch("New password"), (await Parity.Klyroo(new Passwords { Confirm = "x" })).Single().Message);

        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            await Check(new Passwords { Repeat = "abd" });
            Assert.Equal("Repeat et New password diffèrent", (await Parity.Klyroo(new Passwords { Repeat = "x" })).Single().Message);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task A_custom_attribute_gets_the_display_name_member_name_and_object_of_its_member()
    {
        await Check(new Booking());
        await Check(new Booking { Login = "ada@example.com" });
        Assert.Equal("Login name (Login) must differ from Email", (await Parity.Klyroo(new Booking { Login = "ada@example.com" })).Single().Message);
    }

    [Fact]
    public async Task The_error_of_a_custom_attribute_goes_to_the_members_its_result_names()
    {
        await Check(new Booking { Code = "bad" });
        Assert.Equal("Email", (await Parity.Klyroo(new Booking { Code = "bad" })).Single().Member);
    }

    [Fact]
    public async Task A_result_that_names_no_member_goes_to_the_member_of_the_attribute_as_in_mvc()
    {
        // Documented difference: Validator leaves the result without a member (the DataAnnotationsValidator of Blazor shows it in the summary only), MVC puts it
        // on the property, and so does the form.
        Assert.Equal(new Parity.Error("", "Nameless"), Assert.Single(Parity.Validator(new Booking { Tag = "bad" })));
        Assert.Equal(new Parity.Error("Tag", "Nameless"), Assert.Single(await Parity.Klyroo(new Booking { Tag = "bad" })));
    }

    [Fact]
    public async Task The_class_and_validatable_object_run_only_when_the_members_are_valid()
    {
        await Check(new Booking { Guests = 11 });
        await Check(new Booking { Guests = -1 });
        await Check(new Booking { Guests = 13 });
        // A member error stops the checks of the class, which stops IValidatableObject.
        await Check(new Booking { Guests = 11, Login = "ada@example.com" });
        await Check(new Booking { Guests = -1, Code = "bad" });
        Assert.Equal(new Parity.Error("", "Booking: not 13"), Assert.Single(await Parity.Klyroo(new Booking { Guests = 13 })));
    }

    public static TheoryData<string> ProfileCases() => [.. ProfileEdits.Keys];

    private static readonly Dictionary<string, Action<Profile>> ProfileEdits = new()
    {
        ["valid"] = _ => { },
        ["missing name"] = p => p.Name = "",
        ["blank name"] = p => p.Name = "   ",
        ["short name"] = p => p.Name = "A",
        ["long name"] = p => p.Name = "Ada Lovelace King",
        ["bad email"] = p => p.WorkEmail = "nope",
        ["empty email"] = p => p.WorkEmail = "",
        ["blank email"] = p => p.HomeEmail = "  ",
        ["bad url"] = p => p.Site = "not a url",
        ["bad phone"] = p => p.Mobile = "abc",
        ["empty code"] = p => p.Code = "",
        ["short code"] = p => p.Code = "ab",
        ["long short"] = p => p.Short = "12345",
        ["blank letters"] = p => p.Letters = "  ",
        ["lower letters"] = p => p.Letters = "abc",
        ["young"] = p => p.Age = 12,
        ["old"] = p => p.Age = 70,
        ["score over"] = p => p.Score = 5.3,
        ["score far over"] = p => p.Score = 6,
        ["factor under"] = p => p.Factor = 0.4m,
        ["price over"] = p => p.Price = 11m,
        ["price text over"] = p => p.PriceText = "12.5",
        ["exclusive bound"] = p => p.Exclusive = 1,
        ["confirm differs"] = p => p.Confirm = "y",
        ["confirm empty and secret null"] = p => { p.Confirm = ""; p.Secret = null; },
    };

    [Theory]
    [MemberData(nameof(ProfileCases))]
    public async Task With_attribute_messages_and_empty_text_checked_the_form_reports_what_validator_reports(string edit)
    {
        var model = new Profile();
        ProfileEdits[edit](model);
        await CheckAsValidator(model);

        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            model = new Profile();
            ProfileEdits[edit](model);
            await CheckAsValidator(model);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(ProfileCases))]
    public async Task By_default_the_form_reaches_the_verdict_of_validator_except_for_the_documented_cases(string edit)
    {
        var model = new Profile();
        ProfileEdits[edit](model);
        var validator = Parity.Validator(model);
        var klyroo = await Parity.Klyroo(model);
        switch (edit)
        {
            // An empty or blank text passes the attributes other than [Required], as with model binding in ASP.NET Core.
            case "empty email" or "blank email" or "empty code" or "blank letters":
                Assert.NotEmpty(validator);
                Assert.Empty(klyroo);
                break;
            // [Range(1, 5)] on a double: Validator converts 5.3 to the int 5 and accepts it, the engine compares the number itself.
            case "score over":
                Assert.Empty(validator);
                Assert.Equal("Score", Assert.Single(klyroo).Member);
                break;
            // [Compare] compares the texts of the fields: an empty text and null are both no text.
            case "confirm empty and secret null":
                Assert.NotEmpty(validator);
                Assert.Empty(klyroo);
                break;
            default:
                Parity.SameOutcome(validator, klyroo);
                break;
        }
    }

    [Fact]
    public async Task By_default_the_checks_show_the_localized_messages_and_with_AttributeMessages_those_of_the_attributes()
    {
        Assert.Equal(FormMessages.Default.Required, (await Parity.Klyroo(new Profile { Name = "" })).Single().Message);
        Assert.Equal(FormMessages.Default.MaxLength(10), (await Parity.Klyroo(new Profile { Name = "Ada Lovelace King" })).Single().Message);
        Assert.Equal(FormMessages.Default.MinValue("18"), (await Parity.Klyroo(new Profile { Age = 12 })).Single().Message);
        Assert.Equal(FormMessages.Default.InvalidEmail, (await Parity.Klyroo(new Profile { WorkEmail = "nope" })).Single().Message);

        Assert.Equal("The Name field is required.", (await Parity.Klyroo(new Profile { Name = "" }, AsValidator<Profile>())).Single().Message);
        Assert.Equal("The WorkEmail field is not a valid e-mail address.",
            (await Parity.Klyroo(new Profile { WorkEmail = "nope" }, AsValidator<Profile>())).Single().Message);
        var form = FormSchema.For<Profile>(s => AsValidator<Profile>()(s));
        Assert.Null(form.Node("Name").MaxLength);
        Assert.NotEqual(18, form.Node("Age").Min);
    }

    [Fact]
    public async Task The_submit_checks_get_the_services_of_the_controller()
    {
        var services = new Services(new Clock());
        foreach (var trip in new[] { new Trip(), new Trip { Start = new(2026, 1, 1) }, new Trip { Nights = 400 } })
        {
            Parity.Same(Parity.Validator(trip, services), await Parity.Klyroo(trip, s => s.FromDataAnnotations(), services));
        }
        Assert.Equal("No clock", (await Parity.Klyroo(new Trip())).Single().Message);
    }

    [Fact]
    public async Task Resource_messages_and_display_names_follow_the_culture_of_the_validation_as_with_validator()
    {
        var previous = CultureInfo.CurrentUICulture;
        foreach (var culture in new[] { "en", "fr" })
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            try
            {
                var model = new Localized { Code = "ab", Other = "x", Confirm = "y", Must = "ok" };
                var validator = Parity.Validator(model);
                Parity.Same(validator, await Parity.Klyroo(model));
                Parity.Same(validator, await Parity.Klyroo(model, AsValidator<Localized>()));
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        }
    }
}
