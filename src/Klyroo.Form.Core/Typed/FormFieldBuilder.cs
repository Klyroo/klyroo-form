namespace Klyroo.Form;

/// <summary>Configures one field of a typed form: its label, rules, conditions and defaults. Methods return the builder, so a field reads as one chain: <c>f.Required().MaxLength(120)</c>. Settings that only make sense for some kinds of value (<c>AsTextarea</c>, <c>Range</c>, <c>Options</c>) are extension methods that only exist for the types they fit, so a wrong kind does not compile. A column of a repeatable list has its own builder, <see cref="FormCellBuilder{TModel, TItem, TValue}"/>.</summary>
/// <typeparam name="TModel">The model the form is declared for.</typeparam>
/// <typeparam name="TValue">The type of the value of the field.</typeparam>
public sealed class FormFieldBuilder<TModel, TValue> : FormFieldBuilderBase<TModel, TValue, FormFieldBuilder<TModel, TValue>>
{
    internal FormFieldBuilder(ICodecSource<TValue> field)
        : base(field)
    {
    }

    /// <summary>Makes the field required while <paramref name="when"/> returns <c>true</c>. It is evaluated on every validation.</summary>
    /// <param name="when">The condition, given the controller of the form.</param>
    /// <param name="message">The error shown when the value is missing; the localized message of the form when <c>null</c>.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> Required(Func<FormController<TModel>, bool> when, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        return SetRequiredWhen(e => when(e.Form<TModel>()), message);
    }

    /// <summary>Disables the field while <paramref name="when"/> returns <c>true</c>.</summary>
    /// <param name="when">The condition, given the controller of the form.</param>
    /// <param name="reason">Text shown under the control to say why it is disabled.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> DisabledWhen(Func<FormController<TModel>, bool> when, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        return SetDisabledWhen(e => when(e.Form<TModel>()), reason);
    }

    /// <summary>Shows the field only while <paramref name="when"/> returns <c>true</c>. A hidden field is skipped by validation and left out of the model write, and its value stays in the controller.</summary>
    /// <param name="when">The condition, given the controller of the form.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> VisibleWhen(Func<FormController<TModel>, bool> when)
    {
        ArgumentNullException.ThrowIfNull(when);
        return Add(s => s.Condition = e => when(e.Form<TModel>()));
    }

    /// <summary>Works the value out from other fields instead of letting the user type it: a total, a full name, an end date. The value is computed when the form starts and after every change, before the rules run, so they and every condition read the new one. It is validated, written to the model and part of the output like any other, and the control shows it read-only. Whatever else writes the field (<c>Set</c>, a post, an agent) is ignored.</summary>
    /// <param name="compute">Gives the value from the controller of the form. It must only read, and give the same answer until a field changes. It may read other computed fields, but not itself.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> Computed(Func<FormController<TModel>, TValue> compute)
    {
        ArgumentNullException.ThrowIfNull(compute);
        return SetComputed(e => compute(e.Form<TModel>()));
    }

    /// <summary>Adds a rule that also reads the controller, for example to compare the value with another field.</summary>
    /// <param name="isValid">Receives the value and the controller, and returns <c>true</c> when the value is valid.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> Rule(Func<TValue, FormController<TModel>, bool> isValid, string message)
    {
        ArgumentNullException.ThrowIfNull(isValid);
        ArgumentNullException.ThrowIfNull(message);
        return AddRule(message, (value, e) => isValid(value, e.Form<TModel>()));
    }

    /// <summary>Adds an asynchronous rule, for a check that needs I/O such as "is this username free". It runs in the background once the user left the field, and again as they edit it after <paramref name="debounce"/>; submission waits for it. It does not run for an empty value or for a value that already fails a synchronous rule.</summary>
    /// <param name="validate">Receives the value, the controller and a token that is cancelled when the value changes. Returns the error message, or <c>null</c> when the value is valid.</param>
    /// <param name="debounce">How long the value must stay unchanged before a background run starts. The default is 300 milliseconds.</param>
    /// <returns>The builder.</returns>
    public FormFieldBuilder<TModel, TValue> RuleAsync(Func<TValue, FormController<TModel>, CancellationToken, ValueTask<string?>> validate, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(validate);
        return AddRuleAsync((value, e, ct) => validate(value, e.Form<TModel>(), ct), debounce);
    }
}
