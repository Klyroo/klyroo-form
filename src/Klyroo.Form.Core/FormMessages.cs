using System.Globalization;
using Klyroo.Form.Dynamic;

namespace Klyroo.Form;

/// <summary>
/// The built-in validation messages of <see cref="DynamicFormController"/>, which has no UI and so no locale of its own: the required, number bounds, text length,
/// date range and file errors, and the errors the typed model binding adds for integers, numbers out of range, identifiers and values that are not of the type of the member. A new instance holds the English messages. Build a variant with a <c>with</c> expression, give it to the controller with
/// <see cref="DynamicFormSchema.Messages"/> or <see cref="DynamicFormController.Messages"/>, or pick one of the twelve built-in sets (<see cref="FormMessageLocales"/>).
/// The Blazor components do it for you: they give the controller the messages of the current Klyroo.UI locale, see <c>FormTexts</c>.
/// </summary>
/// <remarks>
/// A message that contains a number or a name is a function, so a language can choose its own word order and plural forms. <see cref="DynamicFieldSchema.RequiredMessage"/>
/// and the messages of your own validators are never translated. Messages already computed when the set changes are recomputed from the new one.
/// </remarks>
/// <example>
/// <code>
/// var form = new DynamicFormController(schema) { Messages = FormMessageLocales.Fr };
/// var custom = FormMessages.Default with { Required = "Please fill this in" };
/// </code>
/// </example>
public sealed record FormMessages
{
    /// <summary>Creates the messages with their English defaults.</summary>
    public FormMessages()
    {
    }

    /// <summary>The English messages, shared and read-only.</summary>
    public static FormMessages Default { get; } = new();

    /// <summary>The error of a required field that has no value (<c>"This field is required"</c>). <see cref="DynamicFieldSchema.RequiredMessage"/> wins over it.</summary>
    public string Required { get; init; } = "This field is required";

    /// <summary>The error of a <see cref="FormFieldKind.Number"/> below <see cref="DynamicFieldSchema.Min"/>, given the bound (<c>"Value must be at least 3"</c>).</summary>
    public Func<double, string> MinValue { get; init; } = n => $"Value must be at least {n.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The error of a <see cref="FormFieldKind.Number"/> above <see cref="DynamicFieldSchema.Max"/>, given the bound (<c>"Value must be at most 10"</c>).</summary>
    public Func<double, string> MaxValue { get; init; } = n => $"Value must be at most {n.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The error of a text longer than <see cref="DynamicFieldSchema.MaxLength"/>, given the limit (<c>"Must be at most 20 characters"</c>).</summary>
    public Func<int, string> MaxLength { get; init; } = n => $"Must be at most {n.ToString(CultureInfo.InvariantCulture)} characters";

    /// <summary>The error of a <see cref="FormFieldKind.DateRange"/> whose end is before its start (<c>"The end date must not be before the start date"</c>).</summary>
    public string DateRangeOrder { get; init; } = "The end date must not be before the start date";

    /// <summary>Formats a size for a message and for the file list, with the decimal separator and the unit names of the language (<c>"1.5 MB"</c>, <c>"1,5 Mo"</c>). The default is <see cref="FormFileValue.FormatSize"/>.</summary>
    public Func<long, string> FileSize { get; init; } = bytes => FormFileValue.FormatSize(bytes);

    /// <summary>The error of a <see cref="FormFieldKind.File"/> file above <see cref="DynamicFieldSchema.MaxFileSize"/>, given the file name and the limit as text (<c>"report.pdf is larger than 5 MB"</c>).</summary>
    public Func<string, string, string> FileTooLarge { get; init; } = (name, size) => $"{name} is larger than {size}";

    /// <summary>The error of a <see cref="FormFieldKind.File"/> file that does not match <see cref="DynamicFieldSchema.Accept"/>, given the file name and the accepted list (<c>"photo.gif is not an accepted type (.png,.jpg)"</c>).</summary>
    public Func<string, string, string> FileTypeNotAllowed { get; init; } = (name, accept) => $"{name} is not an accepted type ({accept})";

    /// <summary>The error of a <see cref="FormFieldKind.File"/> field without <see cref="DynamicFieldSchema.Multiple"/> that holds several files (<c>"Choose one file only"</c>).</summary>
    public string SingleFileOnly { get; init; } = "Choose one file only";

    /// <summary>The error of a <see cref="FormFieldKind.File"/> field that holds more files than <see cref="DynamicFieldSchema.MaxFiles"/>, given the limit (<c>"Choose at most 3 files"</c>).</summary>
    public Func<int, string> TooManyFiles { get; init; } = n => n == 1 ? "Choose at most 1 file" : $"Choose at most {n} files";

    /// <summary>The error of a <see cref="FormFieldKind.File"/> field whose files add up above <see cref="DynamicFieldSchema.MaxTotalBytes"/>, given the limit as text (<c>"The files add up to more than 20 MB"</c>).</summary>
    public Func<string, string> FilesTooLarge { get; init; } = size => $"The files add up to more than {size}";

    /// <summary>The error of an integer member of a bound model whose value is not a whole number (<c>"Enter a whole number"</c>). Added by the typed schema, see <c>FormSchema.For</c>.</summary>
    public string WholeNumber { get; init; } = "Enter a whole number";

    /// <summary>The error of a numeric member of a bound model whose value does not fit the type of the member, given the lowest and the highest value of the type as exact invariant text (<c>"Enter a number between -128 and 127"</c>). Added by the typed schema, see <c>FormSchema.For</c>.</summary>
    public Func<string, string, string> NumberOutOfRange { get; init; } = (min, max) => $"Enter a number between {min} and {max}";

    /// <summary>The error of a field of a typed form whose control holds something that is not a value of the type of the member: text in a date field (from a draft, or a custom control that writes free text), two texts in a date range (<c>"Enter a valid value"</c>). The messages above keep their own wording for numbers and identifiers.</summary>
    public string InvalidValue { get; init; } = "Enter a valid value";

    /// <summary>The error of a <see cref="Guid"/> member of a bound model whose text is not an identifier (<c>"Enter a valid identifier"</c>). Added by the typed schema, see <c>FormSchema.For</c>.</summary>
    public string InvalidIdentifier { get; init; } = "Enter a valid identifier";

    /// <summary>The error of a text shorter than its minimum, given the minimum (<c>"Must be at least 8 characters"</c>). Used by the length attributes of <c>Klyroo.Form.DataAnnotations</c>, like the messages below.</summary>
    public Func<int, string> MinLength { get; init; } = n => n == 1 ? "Must be at least 1 character" : $"Must be at least {n.ToString(CultureInfo.InvariantCulture)} characters";

    /// <summary>The error of a list or a multiple choice with fewer items than its minimum, given the minimum (<c>"At least 2 items are needed"</c>).</summary>
    public Func<int, string> MinItems { get; init; } = n => n == 1 ? "At least 1 item is needed" : $"At least {n.ToString(CultureInfo.InvariantCulture)} items are needed";

    /// <summary>The error of a list or a multiple choice with more items than its maximum, given the maximum (<c>"At most 5 items are allowed"</c>).</summary>
    public Func<int, string> MaxItems { get; init; } = n => n == 1 ? "At most 1 item is allowed" : $"At most {n.ToString(CultureInfo.InvariantCulture)} items are allowed";

    /// <summary>The error of a number that must be above a bound and not equal to it, given the bound as exact invariant text (<c>"Value must be greater than 0"</c>).</summary>
    public Func<string, string> GreaterThan { get; init; } = n => $"Value must be greater than {n}";

    /// <summary>The error of a number that must be below a bound and not equal to it, given the bound as exact invariant text (<c>"Value must be less than 100"</c>).</summary>
    public Func<string, string> LessThan { get; init; } = n => $"Value must be less than {n}";

    /// <summary>The error of a text that does not match a regular expression (<c>"This value does not have the expected format"</c>). Say what you expect with the <c>ErrorMessage</c> of the attribute when you can: this message cannot know it.</summary>
    public string InvalidFormat { get; init; } = "This value does not have the expected format";

    /// <summary>The error of a text that is not an e-mail address (<c>"Enter a valid email address"</c>).</summary>
    public string InvalidEmail { get; init; } = "Enter a valid email address";

    /// <summary>The error of a text that is not a phone number (<c>"Enter a valid phone number"</c>).</summary>
    public string InvalidPhone { get; init; } = "Enter a valid phone number";

    /// <summary>The error of a text that is not a full web address (<c>"Enter a full web address, such as https://example.com"</c>).</summary>
    public string InvalidUrl { get; init; } = "Enter a full web address, such as https://example.com";

    /// <summary>The error of a text that is not the number of a payment card (<c>"Enter a valid card number"</c>).</summary>
    public string InvalidCreditCard { get; init; } = "Enter a valid card number";

    /// <summary>The error of a field that must repeat another one, given the label of the other (<c>"Must be the same as “Password”"</c>).</summary>
    public Func<string, string> MustMatch { get; init; } = name => $"Must be the same as “{name}”";
}
