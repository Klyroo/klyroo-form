using System.Text.Json;
using Klyroo.Form.Dynamic;

namespace Klyroo.Form;

/// <summary>What a form exposes to code that drives it without knowing its model type, such as an agent bridge: the form itself, its fields as <see cref="IFormFieldAccess"/> and the actions a person has on a form. <c>FormController&lt;TModel&gt;</c> and <c>DynamicFormController</c> implement it.</summary>
public interface IFormRuntime
{
    /// <summary>The identifier of the form, as set on the schema.</summary>
    string FormKey { get; }

    /// <summary>The title of the form, or <c>null</c>.</summary>
    string? Title { get; }

    /// <summary><c>true</c> when a value differs from the baseline taken at creation, by a reset or after a successful submission.</summary>
    bool IsDirty { get; }

    /// <summary><c>true</c> when the schema declares steps.</summary>
    bool IsStepped { get; }

    /// <summary>The key of the current step, or <c>null</c> for a form without steps.</summary>
    string? CurrentStepKey { get; }

    /// <summary>The fields a person fills in: every stateful leaf field of the form, whether it is visible now or not. Containers, stateless blocks and hidden inputs are not listed. A repeatable list is an <see cref="IFormListFieldAccess"/>, which gives its rows.</summary>
    IReadOnlyList<IFormFieldAccess> Fields { get; }

    /// <summary><c>true</c> while a submission runs. A second submit, and a move to another step, are refused meanwhile.</summary>
    bool IsSubmitting { get; }

    /// <summary><c>true</c> on the first step, and for a form without steps: there is no previous step to go to.</summary>
    bool IsFirstStep { get; }

    /// <summary><c>true</c> on the last step, and for a form without steps: the form is submitted from here.</summary>
    bool IsLastStep { get; }

    /// <summary>Lists the errors to show, in the order of the form, form-level ones last. After <see cref="SubmitAsync"/> or <see cref="NextStepAsync"/> returned <c>false</c>, it says what to correct. Empty when the refusal came from a hook of the application that set no error.</summary>
    /// <returns>The entries, possibly empty.</returns>
    IReadOnlyList<FormErrorEntry> GetErrorEntries();

    /// <summary>Raised synchronously after every change of a value, an error, the step or the submission status.</summary>
    event Action? Changed;

    /// <summary>Validates the form and runs its submission hooks, like the submit button does.</summary>
    /// <param name="cancellationToken">Cancels the wait for the asynchronous rules. The call then throws <see cref="OperationCanceledException"/>, <see cref="IsSubmitting"/> is <c>false</c> again and the form can be submitted again.</param>
    /// <returns><c>true</c> when the form was submitted; <see cref="GetErrorEntries"/> lists the errors when it was not.</returns>
    Task<bool> SubmitAsync(CancellationToken cancellationToken = default);

    /// <summary>Does what the Reset button does: clears errors and touched state, goes back to the first step, and puts every field back to its baseline value in a <c>FormController&lt;TModel&gt;</c>, or to the default of the schema in a <c>DynamicFormController</c>.</summary>
    void Reset();

    /// <summary>Moves to the next step, after validating the current one.</summary>
    /// <param name="cancellationToken">Cancels the wait for the asynchronous rules. The call then throws <see cref="OperationCanceledException"/> and the form stays on its step.</param>
    /// <returns><c>true</c> when the step changed.</returns>
    Task<bool> NextStepAsync(CancellationToken cancellationToken = default);

    /// <summary>Moves to the previous step.</summary>
    /// <param name="cancellationToken">Calls the move off. The call then throws <see cref="OperationCanceledException"/> and the form stays on its step.</param>
    /// <returns><c>true</c> when the step changed.</returns>
    Task<bool> PreviousStepAsync(CancellationToken cancellationToken = default);
}

/// <summary>One field of an <see cref="IFormRuntime"/>, seen as text and JSON so that code that does not know the type of its value can read and write it.</summary>
public interface IFormFieldAccess
{
    /// <summary>The key of the field.</summary>
    string Key { get; }

    /// <summary>The kind of control the field uses.</summary>
    FormFieldKind Kind { get; }

    /// <summary>The label of the field, or its key when it has none.</summary>
    string Label { get; }

    /// <summary><c>true</c> for a password or a one-time code: <see cref="WriteValue"/> writes <c>null</c> for it.</summary>
    bool Sensitive { get; }

    /// <summary><c>true</c> when the field is not in effect now (its condition is false, it is in a hidden container, tab or section, or in a skipped step), so validation and the output ignore it.</summary>
    bool IsHidden { get; }

    /// <summary><c>true</c> when the field is in effect but belongs to a step other than the current one.</summary>
    bool IsOffPage { get; }

    /// <summary><c>true</c> when the field cannot be edited now.</summary>
    bool IsDisabled { get; }

    /// <summary><c>true</c> when the field must have a value now.</summary>
    bool IsRequired { get; }

    /// <summary>The error to show for the field, or <c>null</c>: one your code set, or one found by a validation of a field the user touched. A repeatable list has the error of the list as a whole here, and those of its cells on the cells.</summary>
    string? Error { get; }

    /// <summary><c>true</c> when the value differs from the baseline taken at creation, by a reset or after a successful submission.</summary>
    bool IsDirty { get; }

    /// <summary><c>true</c> while an asynchronous rule checks the value.</summary>
    bool IsValidating { get; }

    /// <summary>The options of a choice field, with their values as text; empty for any other field.</summary>
    IReadOnlyList<FormOptionItem> Options { get; }

    /// <summary>Writes the current value as JSON: a string, a number, a boolean, a list of strings, <c>null</c>, or for a repeatable list an array with an object per row. A sensitive field, and a sensitive column of a list, writes <c>null</c>.</summary>
    /// <param name="writer">Where to write the value.</param>
    void WriteValue(Utf8JsonWriter writer);

    /// <summary>Sets the value from JSON, the way a person would type it: numbers keep their exact digits, a choice is matched by value or by label, a date is read as <c>yyyy-MM-dd</c>. The value is checked against the field before it is stored.</summary>
    /// <param name="value">The JSON value to store.</param>
    /// <returns>Whether the value was accepted, and the reason when it was not.</returns>
    FormWriteResult TrySet(JsonElement value);

    /// <summary>Empties the field: <c>false</c> for a checkbox, an empty list for a multiple choice, no value for the others.</summary>
    /// <returns>Whether the field could be emptied, and the reason when it could not.</returns>
    FormWriteResult Clear();

    /// <summary>Flips a checkbox or a switch.</summary>
    /// <returns>Whether the field could be toggled, and the reason when it could not.</returns>
    FormWriteResult Toggle();

    /// <summary>Puts the field back to its baseline value and clears its error.</summary>
    void Reset();
}

/// <summary>A repeatable list of an <see cref="IFormRuntime"/>: its rows, and each cell as an <see cref="IFormFieldAccess"/>. The entries of <see cref="IFormRuntime.Fields"/> whose <see cref="IFormFieldAccess.Kind"/> is <c>ArrayList</c> or <c>ArrayTable</c> implement it.</summary>
public interface IFormListFieldAccess : IFormFieldAccess
{
    /// <summary>The number of rows.</summary>
    int RowCount { get; }

    /// <summary>Adds a row at the end, with every column at its default, like the add button does.</summary>
    /// <returns>Whether the row was added, and the reason when it was not.</returns>
    FormWriteResult AddRow();

    /// <summary>Removes a row. The rows after it move up.</summary>
    /// <param name="row">The position of the row, from 0.</param>
    /// <returns>Whether the row was removed, and the reason when it was not.</returns>
    FormWriteResult RemoveRow(int row);

    /// <summary>Moves a row to another position. Its errors and its running checks go with it.</summary>
    /// <param name="from">The position of the row, from 0.</param>
    /// <param name="to">The position it takes.</param>
    /// <returns>Whether the row was moved, and the reason when it was not.</returns>
    FormWriteResult MoveRow(int from, int to);

    /// <summary>The cells of a row a person fills in, in the order of the columns, whether they are visible now or not. <see cref="IFormFieldAccess.Key"/> is the key of the column. A cell stays with its row when the rows move; after the row was removed it is hidden and refuses a write. In a row added since the baseline every cell is dirty, and <see cref="IFormFieldAccess.Reset"/> puts it back to the default of the column.</summary>
    /// <param name="row">The position of the row, from 0.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The list has no such row.</exception>
    IReadOnlyList<IFormFieldAccess> GetCells(int row);
}

/// <summary>The result of writing a value into a field through <see cref="IFormFieldAccess"/>.</summary>
/// <param name="Ok"><c>true</c> when the value was stored.</param>
/// <param name="Error">Why the value was refused, or <c>null</c> when it was stored.</param>
public readonly record struct FormWriteResult(bool Ok, string? Error = null)
{
    /// <summary>A write that stored its value.</summary>
    public static FormWriteResult Success => new(true);

    /// <summary>A write that was refused.</summary>
    /// <param name="error">Why it was refused.</param>
    /// <returns>The failed result.</returns>
    public static FormWriteResult Fail(string error) => new(false, error);
}
