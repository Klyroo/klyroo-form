namespace Klyroo.Form;

/// <summary>Checks the whole model of a form when it is submitted, after the rules of its fields passed. Write one for a check that several forms share or that needs services, or to run the validators of another library, and add it with <see cref="FormSchemaBuilder{TModel}.ValidateWith{TValidator}()"/>.</summary>
/// <typeparam name="TModel">The model of the form.</typeparam>
/// <example><code>
/// public sealed class SignupValidator(AccountStore accounts) : IFormValidator&lt;Signup&gt;
/// {
///     public async ValueTask ValidateAsync(Signup model, FormModelErrors&lt;Signup&gt; errors, CancellationToken cancellationToken)
///     {
///         if (await accounts.ExistsAsync(model.Email, cancellationToken)) errors.Add(m =&gt; m.Email, "This address has an account.");
///     }
/// }
/// </code></example>
public interface IFormValidator<TModel>
{
    /// <summary>Checks a model and reports what is wrong with it. The model is valid when nothing is reported.</summary>
    /// <param name="model">The model, written from the values of the form. Only read it: a refused submission puts its previous values back.</param>
    /// <param name="errors">Where to report an error, on a field or on the form as a whole.</param>
    /// <param name="cancellationToken">Cancelled when the submission is called off.</param>
    ValueTask ValidateAsync(TModel model, FormModelErrors<TModel> errors, CancellationToken cancellationToken);
}
