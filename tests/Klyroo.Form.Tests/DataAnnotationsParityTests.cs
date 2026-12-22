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
    public static async Task<List<Error>> Klyroo<TModel>(TModel model, Func<FormSchemaBuilder<TModel>, FormSchemaBuilder<TModel>>? declare = null)
        where TModel : class
    {
        var schema = FormSchema.For<TModel>(s => (declare ?? (b => b.FromDataAnnotations()))(s));
        var controller = new FormController<TModel>(schema, model);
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
        await Check(new MustBeChecked { Accept = false });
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
        await Check(new Tags { Picks = [] });
        await Check(new Tags { Codes = ["a", "b", "c"] });
        await Check(new Tags { Keys = [] });
        await Check(new Tags { Keys = ["a", "b", "c", "d"] });
        Assert.False(FormSchema.For<Tags>(s => s.FromDataAnnotations()).Node("Topics").Required);
    }

    [Fact]
    public async Task Compare_names_the_other_member_by_its_display_name()
    {
        await Check(new Passwords());
        await Check(new Passwords { Confirm = "abd" });
        await Check(new Passwords { Again = "abd" });
        await Check(new Passwords { Repeat = "abd" });
        await Check(new Passwords { Echo = "abd" });
        Assert.Equal("'Confirm password' and 'New password' do not match.", (await Parity.Klyroo(new Passwords { Confirm = "x" })).Single().Message);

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
}
