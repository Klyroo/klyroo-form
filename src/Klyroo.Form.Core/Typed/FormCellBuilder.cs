namespace Klyroo.Form;

/// <summary>Configures one column of a repeatable list of a typed form. It has the settings of a field (<see cref="FormFieldBuilderBase{TModel, TValue, TBuilder}"/>), and its conditions and rules receive the row they run on, a <see cref="FormRow{TItem}"/>, and the controller of the form: they are evaluated for each row, so one cell can be hidden, disabled or required while the same column of the next row is not.</summary>
/// <typeparam name="TModel">The model the form is declared for.</typeparam>
/// <typeparam name="TItem">The type of a row.</typeparam>
/// <typeparam name="TValue">The type of the value of the column.</typeparam>
public sealed class FormCellBuilder<TModel, TItem, TValue> : FormFieldBuilderBase<TModel, TValue, FormCellBuilder<TModel, TItem, TValue>>
{
    internal FormCellBuilder(ICodecSource<TValue> column)
        : base(column)
    {
    }

    /// <summary>Makes the cell required in the rows where <paramref name="when"/> returns <c>true</c>. It is evaluated on every validation.</summary>
    /// <param name="when">The condition, given the row and the controller of the form.</param>
    /// <param name="message">The error shown when the value is missing; the localized message of the form when <c>null</c>.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> Required(Func<FormRow<TItem>, FormController<TModel>, bool> when, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        return SetRequiredWhen(e => when(e.Row<TItem>(), e.Form<TModel>()), message);
    }

    /// <summary>Disables the cell in the rows where <paramref name="when"/> returns <c>true</c>. As for a field this only affects rendering: a disabled cell is still validated and written.</summary>
    /// <param name="when">The condition, given the row and the controller of the form.</param>
    /// <param name="reason">Text shown under the control to say why it is disabled.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> DisabledWhen(Func<FormRow<TItem>, FormController<TModel>, bool> when, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        return SetDisabledWhen(e => when(e.Row<TItem>(), e.Form<TModel>()), reason);
    }

    /// <summary>Shows the cell only in the rows where <paramref name="when"/> returns <c>true</c>. A hidden cell is skipped by validation and left out of the write of its item, and its value stays in the controller.</summary>
    /// <param name="when">The condition, given the row and the controller of the form.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> VisibleWhen(Func<FormRow<TItem>, FormController<TModel>, bool> when)
    {
        ArgumentNullException.ThrowIfNull(when);
        return Add(s => s.Condition = e => when(e.Row<TItem>(), e.Form<TModel>()));
    }

    /// <summary>Names the other columns the rules of this one read, so a change of one of them in a row validates this cell of the row again once it was touched. For the fields outside the list use <c>DependsOn</c>.</summary>
    /// <param name="columns">The columns this one depends on, as <c>Field</c> returned them.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> DependsOnColumns(params FormItem<TItem>[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var keys = columns.Select(c => c.Key).ToArray();
        return Add(s => s.DependsOnColumns = [.. s.DependsOnColumns ?? [], .. keys]);
    }

    /// <summary>Works the value out from the other cells of the row, and from fields of the form, instead of letting the user type it: the total of a line. The value is computed when the form starts and after every change, before the rules run, so they and every condition read the new one. It is validated, written to the model and part of the output like any other, and the control shows it read-only. Whatever else writes the field (<c>Set</c>, a post, an agent) is ignored.</summary>
    /// <param name="compute">Gives the value from the row and the controller of the form. It must only read, and give the same answer until a field changes. It may read other computed fields, but not itself.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> Computed(Func<FormRow<TItem>, FormController<TModel>, TValue> compute)
    {
        ArgumentNullException.ThrowIfNull(compute);
        return SetComputed(e => compute(e.Row<TItem>(), e.Form<TModel>()));
    }

    /// <summary>Calls <paramref name="onChange"/> with the new value and the row after the cell changes, for example to fill another cell of the row.</summary>
    /// <param name="onChange">Receives the new value, the row and the controller.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> OnChange(Action<TValue, FormRow<TItem>, FormController<TModel>> onChange)
    {
        ArgumentNullException.ThrowIfNull(onChange);
        return Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.Watch = (raw, e) => onChange(codec.FromControlOrDefault(raw)!, e.Row<TItem>(), e.Form<TModel>());
        });
    }

    /// <summary>Adds a rule that also reads the row and the controller, for example to compare the cell with another cell of its row.</summary>
    /// <param name="isValid">Receives the value, the row and the controller, and returns <c>true</c> when the value is valid.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> Rule(Func<TValue, FormRow<TItem>, FormController<TModel>, bool> isValid, string message)
    {
        ArgumentNullException.ThrowIfNull(isValid);
        ArgumentNullException.ThrowIfNull(message);
        return AddRule(message, (value, e) => isValid(value, e.Row<TItem>(), e.Form<TModel>()));
    }

    /// <summary>Adds an asynchronous rule, for a check of a cell that needs I/O such as "does this product exist". Each row runs its own: it starts once the user left the cell, and again as they edit it after <paramref name="debounce"/>; submission waits for it. Its answer belongs to the row, wherever the row is by then, and is dropped when the row is gone. It does not run for an empty value or for a value that already fails a synchronous rule.</summary>
    /// <param name="validate">Receives the value, the row, the controller and a token that is cancelled when the cell changes or its row is removed. Returns the error message, or <c>null</c> when the value is valid.</param>
    /// <param name="debounce">How long the value must stay unchanged before a background run starts. The default is 300 milliseconds.</param>
    /// <returns>The builder.</returns>
    public FormCellBuilder<TModel, TItem, TValue> RuleAsync(Func<TValue, FormRow<TItem>, FormController<TModel>, CancellationToken, ValueTask<string?>> validate, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(validate);
        return AddRuleAsync((value, e, ct) => validate(value, e.Row<TItem>(), e.Form<TModel>(), ct), debounce);
    }
}
