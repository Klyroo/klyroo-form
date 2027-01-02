namespace Klyroo.Form;

/// <summary>How <c>FormService.CreateFormAsync</c> opens a form: what it edits, how it looks and how it saves.</summary>
/// <typeparam name="TModel">The model of the form.</typeparam>
public sealed class FormOverlayOptions<TModel>
{
    /// <summary>The model to edit: its values start the form, and a submit writes the values back into it. Without one a submit creates a new model.</summary>
    public TModel? Model { get; init; }

    /// <summary>How to present the form. The default is <see cref="FormShellMode.Modal"/>.</summary>
    public FormShellMode Mode { get; init; } = FormShellMode.Modal;

    /// <summary>The text of the submit button, such as <c>Create</c> for a new item and <c>Save</c> for an existing one. The default is the <c>SubmitLabel</c> of the schema, else the <c>Submit</c> text of the current locale.</summary>
    public string? SubmitLabel { get; init; }

    /// <summary>Your save step, called with the model after validation and the hooks, while the form is still open and shows that it saves. Return <c>true</c> to close the form. Return <c>false</c> to keep it open with what the user typed: the model gets its previous values again. The controller it receives is where you say why, with <c>SetError</c> or <c>SetFormError</c>. An exception keeps the form open too, with a general message. The token is cancelled when the form goes away. Without a save step the form closes as soon as it is valid, and you save after the task ends.</summary>
    public Func<TModel, FormController<TModel>, CancellationToken, Task<bool>>? OnSave { get; init; }
}
