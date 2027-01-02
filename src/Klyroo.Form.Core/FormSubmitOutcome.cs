namespace Klyroo.Form;

/// <summary>Result of a form opened as an overlay with the <c>FormService</c>.</summary>
/// <typeparam name="TModel">The model of the form.</typeparam>
/// <param name="IsCompleted"><c>true</c> when the form was submitted successfully, <c>false</c> when it was closed without submitting.</param>
/// <param name="Model">When completed, the model that was submitted: the one you passed, with the values written into it, or the new one the form created. Otherwise the model you passed (unchanged), or <c>null</c> when you passed none.</param>
public sealed record FormSubmitOutcome<TModel>(bool IsCompleted, TModel? Model);
