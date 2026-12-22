namespace Klyroo.Form;

// Values of the controller, seen the way the attributes expect them.
internal static class FormModelRaw
{
    // No text at all: null, or a text of white space only. ASP.NET Core model binding turns such a text into null (ConvertEmptyStringToNull), so the attributes
    // other than [Required] pass it. An empty list is a value: [MinLength(1)] on a list must see it.
    public static bool IsNoText(object? raw) => raw is null || raw is string text && string.IsNullOrWhiteSpace(text);

    // The value the member gets when the form is written: a nullable string gets null for an empty text.
    public static object? ToMember(object? raw, FormMemberInfo member, bool nullableReference = false) =>
        FormValueMap.FromControl(raw, member.Type, nullableReference);

    public static string Text(object? raw) => raw is null ? "" : FormValueConverter.ToInvariantText(raw);
}
