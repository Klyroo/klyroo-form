using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace Klyroo.Form;

// Maps the attributes of one member onto the settings of its field.
internal static class DataAnnotationsConvention
{
    // The attribute types whose IsValid needs nothing but the value, so they can run while the user types.
    private static readonly HashSet<Type> ContextFree =
    [
        typeof(EmailAddressAttribute), typeof(PhoneAttribute), typeof(UrlAttribute), typeof(RegularExpressionAttribute),
        typeof(MinLengthAttribute), typeof(MaxLengthAttribute), typeof(StringLengthAttribute), typeof(RangeAttribute),
        typeof(CreditCardAttribute), typeof(FileExtensionsAttribute), typeof(Base64StringAttribute), typeof(LengthAttribute),
        typeof(AllowedValuesAttribute), typeof(DeniedValuesAttribute),
    ];

    internal static bool IsContextFree(Type type) => ContextFree.Contains(type);

    public static int? Order(FormMemberInfo member) =>
        member.Property.GetCustomAttributes(typeof(DisplayAttribute), true).OfType<DisplayAttribute>().FirstOrDefault()?.GetOrder();

    // A field the convention went through: its member, its settings (complete once the form is built) and the [Display] name it had then.
    internal sealed class Entry(FormMemberInfo member, FieldSettings settings)
    {
        private readonly string? _display = DisplayName(member);

        public FormMemberInfo Member { get; } = member;

        // The label a person sees: the one of the Field call, else the [Display] name of now, which follows the UI culture.
        public string Label => settings.Label is { } label && label != _display ? label : DisplayName(Member) ?? Member.Name;
    }

    // members finds a field of the form by its key, once the form is built (for [Compare], whose other member may be declared later).
    public static void Apply(FormFieldConventionContext context, Func<string, Entry?> members, DataAnnotationsOptions options)
    {
        var member = context.Member;
        var settings = context.Settings;
        var attributes = member.Property.GetCustomAttributes(true);
        var display = attributes.OfType<DisplayAttribute>().FirstOrDefault();
        // The name in the messages: the label of the field, or the name Validator gives (the [Display] name, else the member name).
        var name = display?.GetName() ?? (options.AttributeMessages ? member.Name : settings.Label ?? member.Name);
        if (display?.GetName() is { } label) settings.Label = label;
        if (display?.GetDescription() is { } description) settings.Description = description;
        if (display?.GetPrompt() is { } prompt) settings.Placeholder = prompt;

        if (attributes.OfType<EditableAttribute>().Any(a => !a.AllowEdit) || attributes.OfType<ReadOnlyAttribute>().Any(a => a.IsReadOnly))
        {
            settings.Disabled = true;
        }

        if (attributes.OfType<DataTypeAttribute>().FirstOrDefault() is { } dataType) ApplyDataType(member, dataType.DataType, settings);

        var rules = new List<ValidatorRule>();
        var target = new Target(member, settings, name, rules, members, options, context.IsColumn);
        foreach (var attribute in attributes.OfType<ValidationAttribute>())
        {
            Map(target, attribute);
        }
        if (rules.Count > 0) settings.Validators = [.. settings.Validators ?? [], .. rules];
    }

    private static void ApplyDataType(FormMemberInfo member, DataType dataType, FieldSettings settings)
    {
        var isText = member.UnderlyingType == typeof(string);
        var isMoment = member.UnderlyingType == typeof(DateTime) || member.UnderlyingType == typeof(DateTimeOffset);
        switch (dataType)
        {
            case DataType.Password when isText:
                settings.Kind = FormFieldKind.Password;
                break;
            case DataType.MultilineText when isText:
                settings.Kind = FormFieldKind.Textarea;
                break;
            case DataType.PhoneNumber when isText:
                settings.Kind = FormFieldKind.PhoneNumber;
                break;
            case DataType.Date when isText || isMoment:
                settings.Kind = FormFieldKind.Date;
                break;
            case DataType.DateTime when isText || isMoment:
                settings.Kind = FormFieldKind.DateTime;
                break;
        }
    }

    // What a mapping needs to know about the field it adds to.
    private sealed class Target(FormMemberInfo member, FieldSettings settings, string name, List<ValidatorRule> rules, Func<string, Entry?> members,
        DataAnnotationsOptions options, bool isColumn)
    {
        public bool IsColumn { get; } = isColumn;

        public FormMemberInfo Member { get; } = member;

        public FieldSettings Settings { get; } = settings;

        public string Name { get; } = name;

        public List<ValidatorRule> Rules { get; } = rules;

        public Func<string, Entry?> Members { get; } = members;

        public DataAnnotationsOptions Options { get; } = options;

        // Whether an empty text gives the member null, read once the declaration is complete: NullWhenEmpty of the Field call is set after the conventions run.
        public Func<bool> NullableReference { get; } = Nullability(member, settings);
    }

    private static Func<bool> Nullability(FormMemberInfo member, FieldSettings settings)
    {
        bool? known = null;
        return () => known ??= member.Type == typeof(string) && FormNullability.IsNullableReference(member.Property, settings.NullWhenEmpty);
    }

    private static void Map(Target target, ValidationAttribute attribute)
    {
        var (member, settings, display, rules, members, options) = (target.Member, target.Settings, target.Name, target.Rules, target.Members, target.Options);
        var type = attribute.GetType();
        // A message of the developer, or the messages of the attributes for every attribute: the attribute checks the value and the engine shows its message.
        var custom = HasMessage(attribute) || options.AttributeMessages;
        var isText = member.UnderlyingType == typeof(string);

        if (type == typeof(RequiredAttribute))
        {
            MapRequired(target, (RequiredAttribute)attribute, custom);
        }
        else if (attribute is StringLengthAttribute { } length && type == typeof(StringLengthAttribute) && isText)
        {
            if (!custom) settings.MaxLength = length.MaximumLength;
            if (custom || length.MinimumLength > 0) rules.Add(Rule(target, attribute, "stringLength", custom));
        }
        else if (attribute is MaxLengthAttribute { } max && type == typeof(MaxLengthAttribute) && isText && max.Length >= 0)
        {
            if (custom) rules.Add(Rule(target, attribute, "maxLength", custom));
            else settings.MaxLength = max.Length;
        }
        else if (attribute is RangeAttribute range && type == typeof(RangeAttribute) && settings.Kind == FormFieldKind.Number && !custom
            && IsInclusive(range) && (range.OperandType == typeof(double) || range.OperandType == typeof(int)))
        {
            settings.Min = Convert.ToDouble(range.Minimum, CultureInfo.InvariantCulture);
            settings.Max = Convert.ToDouble(range.Maximum, CultureInfo.InvariantCulture);
        }
        else if (attribute is CompareAttribute compare && type == typeof(CompareAttribute))
        {
            var other = member.SiblingKey(compare.OtherProperty);
            // The other member of a column is the cell beside it.
            if (target.IsColumn) settings.DependsOnColumns = [.. settings.DependsOnColumns ?? [], other];
            else settings.DependsOn = [.. settings.DependsOn ?? [], other];
            rules.Add(new ValidatorRule("compare", attribute.FormatErrorMessage(display), (raw, scope) => options.ValidateEmptyText
                ? Equals(FormModelRaw.ToMember(raw, member, target.NullableReference()), OtherValue(scope.Sibling(other), members(other)?.Member))
                : SameText(raw, scope.Sibling(other)))
            {
                LocalizedMessage = custom
                    ? _ => CompareMessage(compare, DisplayName(member, display), members(other)?.Member)
                    : m => m.MustMatch(members(other)?.Label ?? compare.OtherProperty),
            });
        }
        else if (ContextFree.Contains(type))
        {
            rules.Add(Rule(target, attribute, type.Name.Replace("Attribute", "", StringComparison.Ordinal), custom));
        }
    }

    // The value of the other member of [Compare] as that member gets it, or the value of the control when it has no field of the model.
    private static object? OtherValue(object? raw, FormMemberInfo? other) =>
        other is null ? raw : FormModelRaw.ToMember(raw, other, other.Type == typeof(string) && FormNullability.IsNullableReference(other.Property, null));

    // [Required] means what RequiredAttribute.IsValid says of the value the member gets: not null, and for a string not empty or blank unless AllowEmptyStrings.
    private static void MapRequired(Target target, RequiredAttribute required, bool custom)
    {
        var (member, settings, display, rules) = (target.Member, target.Settings, target.Name, target.Rules);
        switch (Requirement(member, required))
        {
            case RequiredCheck.Engine:
                settings.Required = true;
                if (custom) settings.RequiredMessage = required.FormatErrorMessage(display);
                break;
            case RequiredCheck.NotNull:
                rules.Add(new ValidatorRule("required", custom ? required.FormatErrorMessage(display) : FormMessages.Default.Required,
                    (raw, _) => FormModelRaw.ToMember(raw, member, target.NullableReference()) is not null)
                {
                    LocalizedMessage = custom ? _ => required.FormatErrorMessage(DisplayName(member, display)) : m => m.Required,
                });
                break;
        }
    }

    private enum RequiredCheck
    {
        // The required check of the engine: a missing value is exactly what the attribute refuses.
        Engine,

        // A rule that refuses null only: the engine would also refuse a value the attribute accepts.
        NotNull,

        // The member never gets null, so the attribute always passes.
        Never,
    }

    private static RequiredCheck Requirement(FormMemberInfo member, RequiredAttribute required)
    {
        var type = member.Type;
        // A blank text is missing for both, unless AllowEmptyStrings, where only null is.
        if (type == typeof(string)) return required.AllowEmptyStrings ? RequiredCheck.NotNull : RequiredCheck.Engine;
        // A bool is never null, and false is a value: [Required] does not mean "checked" (that is [Range(typeof(bool), "true", "true")]).
        if (type == typeof(bool)) return RequiredCheck.Never;
        // A bool? is missing when null only; the engine would refuse false too.
        if (type == typeof(bool?)) return RequiredCheck.NotNull;
        // A number, a date or an enum: the member cannot be null, and an empty input is no value of it (ASP.NET Core model binding refuses it too), so it stays
        // the required check of the engine.
        if (type.IsValueType) return RequiredCheck.Engine;
        // A list is written as an empty list, never as null, so the attribute passes; [MinLength(1)] asks for an item.
        if (typeof(System.Collections.IEnumerable).IsAssignableFrom(type)) return RequiredCheck.Never;
        return RequiredCheck.Engine;
    }

    // The text of CompareAttribute.FormatErrorMessage when it has no message of its own (SR.CompareAttribute_MustMatch).
    private const string CompareDefault = "'{0}' and '{1}' do not match.";

    // The message Validator gives: CompareAttribute names the other member by its [Display] name, which it reads from the model in IsValid (OtherPropertyDisplayName),
    // and by its member name before that. A rule that runs while the user types has no model to give it, so the name is put in the text of the message, found
    // as the one of the attribute that FormatErrorMessage produces.
    internal static string CompareMessage(CompareAttribute compare, string name, FormMemberInfo? other)
    {
        var formatted = compare.FormatErrorMessage(name);
        var otherName = other is null ? null : DisplayName(other, compare.OtherProperty);
        if (otherName is null || compare.OtherPropertyDisplayName is not null || otherName == compare.OtherProperty) return formatted;
        foreach (var text in new[] { compare.ErrorMessage, ResourceText(compare), CompareDefault })
        {
            if (text is null) continue;
            try
            {
                if (string.Format(CultureInfo.CurrentCulture, text, name, compare.OtherProperty) == formatted)
                {
                    return string.Format(CultureInfo.CurrentCulture, text, name, otherName);
                }
            }
            catch (FormatException)
            {
                // Not the text of the message.
            }
        }
        return formatted;
    }

    // The resource text of the message, as ValidationAttribute reads it: a static property of the resource type.
    private static string? ResourceText(ValidationAttribute attribute) =>
        attribute.ErrorMessageResourceType is { } type && attribute.ErrorMessageResourceName is { } name
            ? type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string
            : null;

    private static bool IsInclusive(RangeAttribute range) => !range.MinimumIsExclusive && !range.MaximumIsExclusive;

    // A message the developer chose: the engine one is used only when there is none.
    internal static bool HasMessage(ValidationAttribute attribute) =>
        (!string.IsNullOrEmpty(attribute.ErrorMessage) && attribute.ErrorMessage != DefaultMessages.GetValueOrDefault(attribute.GetType()))
        || attribute.ErrorMessageResourceName is not null;

    // These attributes give their default text as their ErrorMessage.
    private static readonly Dictionary<Type, string?> DefaultMessages = new ValidationAttribute[]
    {
        new EmailAddressAttribute(), new PhoneAttribute(), new UrlAttribute(), new CreditCardAttribute(), new FileExtensionsAttribute(),
        new AllowedValuesAttribute(), new DeniedValuesAttribute(),
    }.ToDictionary(a => a.GetType(), a => a.ErrorMessage);

    // The attribute checks the value the member gets. A missing or blank text is Required's business, as for model binding in ASP.NET Core, unless
    // ValidateEmptyText; an empty list is a value, which [MinLength] checks. The message is the localized one of the form, or the one of the attribute when it is
    // custom or the form has none. That one is worked out again when the rule fails (with the [Display] name of that moment) so a resource message follows the UI
    // culture of the validation, not the one that was current when the form was built. The text computed now is only the default.
    private static ValidatorRule Rule(Target target, ValidationAttribute attribute, string key, bool custom)
    {
        var (member, display, options) = (target.Member, target.Name, target.Options);
        return new(key, attribute.FormatErrorMessage(display), (raw, _) =>
        {
            if (!options.ValidateEmptyText && FormModelRaw.IsNoText(raw)) return true;
            return attribute.IsValid(FormModelRaw.ToMember(raw, member, target.NullableReference()));
        })
        {
            LocalizedMessage = _ => attribute.FormatErrorMessage(DisplayName(member, display)),
            ValueMessage = custom ? null : (messages, raw) => Message(messages, attribute, FormModelRaw.ToMember(raw, member, target.NullableReference())),
        };
    }

    // The localized message of an attribute for a value it refused, or null when the form has none for it.
    private static string? Message(FormMessages messages, ValidationAttribute attribute, object? value) => attribute switch
    {
        StringLengthAttribute length when value is string text => LengthMessage(messages, text.Length, isText: true, length.MinimumLength, length.MaximumLength),
        LengthAttribute length when Count(value) is { } count => LengthMessage(messages, count, value is string, length.MinimumLength, length.MaximumLength),
        MinLengthAttribute length when Count(value) is { } count => LengthMessage(messages, count, value is string, length.Length, int.MaxValue),
        MaxLengthAttribute length when Count(value) is { } count => LengthMessage(messages, count, value is string, 0, length.Length),
        RangeAttribute range => RangeMessage(messages, range, value),
        EmailAddressAttribute => messages.InvalidEmail,
        PhoneAttribute => messages.InvalidPhone,
        UrlAttribute => messages.InvalidUrl,
        CreditCardAttribute => messages.InvalidCreditCard,
        RegularExpressionAttribute => messages.InvalidFormat,
        FileExtensionsAttribute extensions when value is string name => messages.FileTypeNotAllowed(name, extensions.Extensions),
        AllowedValuesAttribute or DeniedValuesAttribute or Base64StringAttribute => messages.InvalidValue,
        _ => null,
    };

    private static string LengthMessage(FormMessages messages, int count, bool isText, int min, int max) => (count < min, isText) switch
    {
        (true, true) => messages.MinLength(min),
        (true, false) => messages.MinItems(min),
        (false, true) => messages.MaxLength(max),
        (false, false) => messages.MaxItems(max),
    };

    // The length of a text or the number of items of a list, as the length attributes count them.
    private static int? Count(object? value) => value switch
    {
        string text => text.Length,
        System.Collections.ICollection items => items.Count,
        System.Collections.IEnumerable items => items.Cast<object?>().Count(),
        _ => null,
    };

    // The bound the number is on the wrong side of. The bounds are the converted ones: the attribute has just checked a value. Dates and other types keep the
    // message of the attribute.
    private static string? RangeMessage(FormMessages messages, RangeAttribute range, object? value)
    {
        // A box that must be checked.
        if (range.OperandType == typeof(bool)) return range is { Minimum: true, Maximum: true } ? messages.Required : null;
        if (Type.GetTypeCode(range.OperandType) is not (>= TypeCode.SByte and <= TypeCode.Decimal)) return null;
        var (min, max) = (Convert.ToDouble(range.Minimum, CultureInfo.InvariantCulture), Convert.ToDouble(range.Maximum, CultureInfo.InvariantCulture));
        var number = value is string text && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : value;
        if (!FormValueConverter.TryCompareToBound(number, max, out var above)) return messages.InvalidValue;
        if (above > 0 || (above == 0 && range.MaximumIsExclusive))
        {
            return range.MaximumIsExclusive ? messages.LessThan(Text(range.Maximum)) : messages.MaxValue(max.ToString(CultureInfo.InvariantCulture));
        }
        return range.MinimumIsExclusive ? messages.GreaterThan(Text(range.Minimum)) : messages.MinValue(min.ToString(CultureInfo.InvariantCulture));

        static string Text(object bound) => Convert.ToString(bound, CultureInfo.InvariantCulture)!;
    }

    private static string DisplayName(FormMemberInfo member, string fallback) => DisplayName(member) ?? fallback;

    private static string? DisplayName(FormMemberInfo member) =>
        member.Property.GetCustomAttributes(typeof(DisplayAttribute), true).OfType<DisplayAttribute>().FirstOrDefault()?.GetName();

    private static bool SameText(object? a, object? b) =>
        string.Equals(FormModelRaw.Text(a), FormModelRaw.Text(b), StringComparison.Ordinal);
}
