using System.Diagnostics.CodeAnalysis;

namespace Klyroo.Form;

/// <summary>Reads the <c>System.ComponentModel.DataAnnotations</c> attributes of a model into a form declared with <see cref="FormSchema.For{TModel}"/>.</summary>
public static class FormModelDataAnnotationsExtensions
{
    private const DynamicallyAccessedMemberTypes ModelMembers =
        DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicParameterlessConstructor;

    /// <summary>
    /// Applies the data annotations of the members that have a field, and checks the rest at submit.
    /// <list type="bullet">
    /// <item><c>[Display]</c>: <c>Name</c> is the label, <c>Description</c> the description, <c>Prompt</c> the placeholder and <c>Order</c> the position.</item>
    /// <item><c>[Editable(false)]</c> and <c>[ReadOnly(true)]</c> disable the field. <c>[DataType]</c> picks the kind for <c>Password</c>, <c>MultilineText</c>, <c>PhoneNumber</c>, <c>Date</c> and <c>DateTime</c>.</item>
    /// <item><c>[Required]</c> means what <see cref="System.ComponentModel.DataAnnotations.RequiredAttribute"/> says of the value the member gets: on a string, a number, a date, an enum or a file it is the required check of the field; on a <see cref="bool"/>? or with <c>AllowEmptyStrings</c> a rule that refuses <c>null</c> only; on a <see cref="bool"/> or a list nothing, since the member is never <c>null</c> (use <c>[Range(typeof(bool), "true", "true")]</c> for a box that must be checked and <c>[MinLength(1)]</c> for a list that needs an item). <c>[StringLength]</c> and <c>[MaxLength]</c> on a string are the length limit of the field, and <c>[Range]</c> with <see cref="int"/> or <see cref="double"/> inclusive bounds on a number is the bounds of the field, so the engine checks them with its own, localized messages.</item>
    /// <item>A <c>[StringLength]</c> with a <c>MinimumLength</c> also gets a validator rule for the minimum. A <c>[Range]</c> with <c>typeof(decimal)</c> or text bounds, an exclusive bound, or on a field that is not a number is a validator rule only.</item>
    /// <item><c>[MinLength]</c>, <c>[RegularExpression]</c>, <c>[EmailAddress]</c>, <c>[Phone]</c>, <c>[Url]</c>, <c>[CreditCard]</c>, <c>[Compare]</c> and the other built-in attributes the engine has no rule for become a validator rule that runs while the user edits, with a localized message of the form (<see cref="FormMessages"/>). A <c>[Range]</c> on a date or another type that is not a number has the message of the attribute.</item>
    /// <item>An <c>ErrorMessage</c> (or a resource message) that the developer set replaces the engine message on <c>[Required]</c> (fixed when the form is built, like the label, description and placeholder), turns <c>[StringLength]</c>, <c>[MaxLength]</c> and <c>[Range]</c> into validator rules that use it, and is the message of the other attributes. A resource message and the <c>[Display]</c> name in it are worked out when the rule fails, so they follow the UI culture of the validation.</item>
    /// <item>Any other <see cref="System.ComponentModel.DataAnnotations.ValidationAttribute"/> (your own, or a subclass of a built-in one), attributes on the model class and <see cref="System.ComponentModel.DataAnnotations.IValidatableObject"/> run at submit, on the model built from the values, after the field rules passed. Their <c>ValidationContext</c> offers the services of the controller (<see cref="FormController{TModel}.Services"/>), which the components set to those of the user. Their errors go to the field of the member they name, or to the form.</item>
    /// <item>A model passes and fails as it does with <c>Validator.TryValidateObject</c> on the model the form writes. By default the checks show the localized messages of the form, and an empty or blank text passes the attributes other than <c>[Required]</c>, as with ASP.NET Core model binding: the overload that takes <see cref="DataAnnotationsOptions"/> gives the messages and the empty-text checks of <c>Validator</c>.</item>
    /// </list>
    /// </summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="builder">The builder of the form.</param>
    /// <returns>The builder.</returns>
    public static FormSchemaBuilder<TModel> UseDataAnnotations<[DynamicallyAccessedMembers(ModelMembers)] TModel>(this FormSchemaBuilder<TModel> builder) =>
        UseDataAnnotations(builder, static _ => { });

    /// <summary>Applies the data annotations of the members that have a field, and checks the rest at submit, with the choices of <paramref name="configure"/>: the messages of the attributes and the check of empty texts (see <see cref="DataAnnotationsOptions"/>, and <see cref="UseDataAnnotations{TModel}(FormSchemaBuilder{TModel})"/> for what each attribute becomes).</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="builder">The builder of the form.</param>
    /// <param name="configure">Sets the options, as in <c>o =&gt; o.AttributeMessages = true</c>.</param>
    /// <returns>The builder.</returns>
    public static FormSchemaBuilder<TModel> UseDataAnnotations<[DynamicallyAccessedMembers(ModelMembers)] TModel>(this FormSchemaBuilder<TModel> builder,
        Action<DataAnnotationsOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        var options = new DataAnnotationsOptions();
        configure(options);
        var members = new List<FormMemberInfo>();
        // By type too: a column of a list and a field of the model may have the same key.
        var byKey = new Dictionary<(Type Model, string Key), DataAnnotationsConvention.Entry>();
        builder.Convention(field =>
        {
            members.Add(field.Member);
            var model = field.Member.ModelType;
            byKey[(model, field.Member.Key)] = new DataAnnotationsConvention.Entry(field.Member, field.Settings);
            DataAnnotationsConvention.Apply(field, key => byKey.GetValueOrDefault((model, key)), options);
        });
        builder.Order(DataAnnotationsConvention.Order);
        builder.Validate(new SubmitValidator<TModel>(members).Validate);
        return builder;
    }

    /// <summary>Declares a field for every public readable and writable member of the model (<c>AllMembers()</c>) and reads their data annotations (see <see cref="UseDataAnnotations{TModel}(FormSchemaBuilder{TModel})"/>). It is the whole declaration of a form that is described by attributes: fields are sorted by <c>[Display(Order = ...)]</c> and then by declaration.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="builder">The builder of the form.</param>
    /// <returns>The builder.</returns>
    public static FormSchemaBuilder<TModel> FromDataAnnotations<[DynamicallyAccessedMembers(ModelMembers)] TModel>(this FormSchemaBuilder<TModel> builder) =>
        FromDataAnnotations(builder, static _ => { });

    /// <summary>Declares a field for every public readable and writable member of the model and reads their data annotations with the choices of <paramref name="configure"/> (see <see cref="DataAnnotationsOptions"/>). To get, field by field, the results of <c>Validator.TryValidateObject</c>: <c>s.FromDataAnnotations(o =&gt; { o.AttributeMessages = true; o.ValidateEmptyText = true; })</c>.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="builder">The builder of the form.</param>
    /// <param name="configure">Sets the options.</param>
    /// <returns>The builder.</returns>
    public static FormSchemaBuilder<TModel> FromDataAnnotations<[DynamicallyAccessedMembers(ModelMembers)] TModel>(this FormSchemaBuilder<TModel> builder,
        Action<DataAnnotationsOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.AllMembers().UseDataAnnotations(configure);
    }
}
