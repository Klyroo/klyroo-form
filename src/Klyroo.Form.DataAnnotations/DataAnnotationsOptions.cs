namespace Klyroo.Form;

/// <summary>
/// How <c>UseDataAnnotations</c> and <c>FromDataAnnotations</c> check the attributes. The defaults give the localized messages of the form and treat an empty text
/// as ASP.NET Core model binding does. Set <see cref="AttributeMessages"/> and <see cref="ValidateEmptyText"/> to get, field by field, what
/// <see cref="System.ComponentModel.DataAnnotations.Validator.TryValidateObject(object, System.ComponentModel.DataAnnotations.ValidationContext, ICollection{System.ComponentModel.DataAnnotations.ValidationResult}?, bool)"/>
/// gives for the model the form writes.
/// </summary>
public sealed class DataAnnotationsOptions
{
    /// <summary>
    /// <c>true</c> to check every attribute with the attribute itself and show its own message, naming the member as <c>Validator</c> does (its <c>[Display]</c>
    /// name, else its member name). <c>[Required]</c> then says <c>The Name field is required.</c>, and <c>[StringLength]</c>, <c>[MaxLength]</c> and <c>[Range]</c>
    /// are validator rules instead of the length limit and the bounds of the field: their messages are the ones of the attribute, the input gets no
    /// <c>maxlength</c>, <c>min</c> or <c>max</c>, and the value is compared the way the attribute compares it (<c>[Range(1, 5)]</c> on a <see cref="double"/>
    /// converts the value to an <see cref="int"/> first, so 5.3 passes).
    /// <c>false</c>, the default: the engine checks <c>[Required]</c>, the length limit and the inclusive <see cref="int"/> or <see cref="double"/> bounds with
    /// the localized messages of the form (<see cref="FormMessages"/>), compares numbers exactly, and the messages of the other attributes name the field by its label.
    /// </summary>
    public bool AttributeMessages { get; set; }

    /// <summary>
    /// <c>true</c> to give an empty or blank text to the attributes as the member gets it (an empty text for a <see cref="string"/>, <c>null</c> for a
    /// <c>string?</c>), as <c>Validator</c> does on the model: <c>[EmailAddress]</c> and <c>[MinLength(3)]</c> then refuse an empty <see cref="string"/>, and
    /// <c>[Compare]</c> compares the values of the two members (an empty <see cref="string"/> differs from a <c>null</c> <c>string?</c>).
    /// <c>false</c>, the default: an empty or blank text passes every attribute but <c>[Required]</c>, as with ASP.NET Core model binding, which turns it into
    /// <c>null</c> (<c>ConvertEmptyStringToNull</c>), and <c>[Compare]</c> compares the texts of the two fields.
    /// </summary>
    public bool ValidateEmptyText { get; set; }

    /// <summary>
    /// The services that the <see cref="System.ComponentModel.DataAnnotations.ValidationContext"/> of the submit checks offers through <c>GetService</c>: your own
    /// attributes and <see cref="System.ComponentModel.DataAnnotations.IValidatableObject"/> receive it, as they receive the services of the request in MVC.
    /// The schema keeps it for its lifetime, so give a provider that lives as long (the root provider of the app), not the scope of one request.
    /// <c>null</c>, the default, offers none.
    /// </summary>
    public IServiceProvider? Services { get; set; }
}
