using System.Numerics;

namespace Klyroo.Form;

/// <summary>The settings of a typed field that only fit some kinds of value. Each method is constrained on the type of the value, so declaring a text area for a number, or a range for a string, does not compile.</summary>
public static class FormFieldBuilderExtensions
{
    /// <summary>Renders a text field as a multi-line text area.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsTextarea<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Textarea);
    }

    /// <summary>Renders a text field as a masked password input with a show/hide toggle.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="requirements">Rules the password must satisfy, checked in order on validation and shown as a checklist under the field. The first failing rule becomes the error.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsPassword<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field, params FormPasswordRequirement[] requirements)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(requirements);
        return field.SetKind(FormFieldKind.Password, s => s.PasswordRequirements = requirements.Length == 0 ? null : requirements);
    }

    /// <summary>Renders a text field as a phone number input. The format is not validated.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsPhone<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.PhoneNumber);
    }

    /// <summary>Renders a text field as a color input. The value is <c>#rrggbb</c>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsColor<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.ColorPicker);
    }

    /// <summary>Renders a text field as a one-time code input.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="length">The number of characters of the code, which is the <c>maxlength</c> of the input.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsOneTimeCode<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field, int length = 6)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.OneTimeCode, s => s.MaxLength = length);
    }

    /// <summary>Limits the number of characters of a text value. It is checked on validation and is the <c>maxlength</c> of the input.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TString">The type of the value of the field: a <see cref="string"/>, nullable or not.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="maxLength">The largest accepted number of characters.</param>
    /// <returns>The builder.</returns>
    public static TBuilder MaxLength<TModel, TString, TBuilder>(this FormFieldBuilderBase<TModel, TString, TBuilder> field, int maxLength)
        where TString : class?, IComparable<string>?, IEquatable<string>?
        where TBuilder : FormFieldBuilderBase<TModel, TString, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.MaxLength = maxLength);
    }

    /// <summary>Bounds a number. The bounds are checked on validation and when a value is written (an agent, <c>Set</c>), and are the <c>min</c> and <c>max</c> of the input. They are stored as <see cref="double"/>, but a value is compared with them digit for digit (a <see cref="decimal"/> of 100.0000000000000001 is above a maximum of 100, a <see cref="long"/> of 2^53 + 1 is above a maximum of 2^53), and the type of the member adds its own exact limits.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="min">The smallest accepted value.</param>
    /// <param name="max">The largest accepted value.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Range<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, TValue min, TValue max)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s =>
        {
            s.Min = double.CreateSaturating(min);
            s.Max = double.CreateSaturating(max);
        });
    }

    /// <summary>Bounds an optional number. See <see cref="Range{TModel, TValue, TBuilder}(FormFieldBuilderBase{TModel, TValue, TBuilder}, TValue, TValue)"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="min">The smallest accepted value.</param>
    /// <param name="max">The largest accepted value.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Range<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue?, TBuilder> field, TValue min, TValue max)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s =>
        {
            s.Min = double.CreateSaturating(min);
            s.Max = double.CreateSaturating(max);
        });
    }

    /// <summary>Sets the <c>step</c> of a number input.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="step">The step. It is not validated.</param>
    /// <returns>The builder.</returns>
    public static TBuilder StepBy<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, TValue step)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.Step = double.CreateSaturating(step));
    }

    /// <summary>Sets the <c>step</c> of an optional number input.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="step">The step. It is not validated.</param>
    /// <returns>The builder.</returns>
    public static TBuilder StepBy<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue?, TBuilder> field, TValue step)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.Step = double.CreateSaturating(step));
    }

    /// <summary>Renders a number as a range slider, bounded by <see cref="Range{TModel, TValue, TBuilder}(FormFieldBuilderBase{TModel, TValue, TBuilder}, TValue, TValue)"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsSlider<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Slider);
    }

    /// <summary>Renders an optional number as a range slider. The slider shows its minimum while the value is empty.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The number type.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsSlider<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue?, TBuilder> field)
        where TValue : struct, INumber<TValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Slider);
    }

    /// <summary>Renders a whole number as a star rating from 1 to <paramref name="stars"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="stars">The number of stars.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsRating<TModel, TBuilder>(this FormFieldBuilderBase<TModel, int, TBuilder> field, int stars = 5)
        where TBuilder : FormFieldBuilderBase<TModel, int, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Rating, s => s.Max = stars);
    }

    /// <summary>Renders an optional whole number as a star rating from 1 to <paramref name="stars"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="stars">The number of stars.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsRating<TModel, TBuilder>(this FormFieldBuilderBase<TModel, int?, TBuilder> field, int stars = 5)
        where TBuilder : FormFieldBuilderBase<TModel, int?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Rating, s => s.Max = stars);
    }

    /// <summary>Renders a boolean as a switch instead of a checkbox.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsSwitch<TModel, TBuilder>(this FormFieldBuilderBase<TModel, bool, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, bool, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Switch);
    }

    /// <summary>Renders an optional boolean as a switch instead of a checkbox.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsSwitch<TModel, TBuilder>(this FormFieldBuilderBase<TModel, bool?, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, bool?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Switch);
    }

    /// <summary>Gives a field its options and renders it as a select list, unless <c>AsRadio</c> or <c>AsAutoComplete</c> chose another control. The values are stored in the model as <typeparamref name="TValue"/>; the control only sees their invariant text.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="options">The choices.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Options<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, IEnumerable<FormOption<TValue>> options)
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(options);
        var list = options.ToList();
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.Options = ToItems(codec, list);
        });
    }

    /// <summary>Gives an optional field its options. See <see cref="Options{TModel, TValue, TBuilder}(FormFieldBuilderBase{TModel, TValue, TBuilder}, IEnumerable{FormOption{TValue}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field, without <see cref="Nullable{T}"/>.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="options">The choices.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Options<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue?, TBuilder> field, IEnumerable<FormOption<TValue>> options)
        where TValue : struct
        where TBuilder : FormFieldBuilderBase<TModel, TValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(options);
        var list = options.ToList();
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue?>)s.Codec!;
            s.Options = list.Select(o => Item(codec.Format(o.Value), o)).ToList();
        });
    }

    /// <summary>Computes the options from the controller, for example to depend on another field. The options are computed again on every render.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="options">Computes the choices from the controller of the form.</param>
    /// <returns>The builder.</returns>
    public static FormFieldBuilder<TModel, TValue> Options<TModel, TValue>(this FormFieldBuilder<TModel, TValue> field, Func<FormController<TModel>, IReadOnlyList<FormOption<TValue>>> options)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(options);
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.OptionsFactory = e => ToItems(codec, options(e.Form<TModel>()));
        });
    }

    /// <summary>Computes the options of an optional field from the controller. See <see cref="Options{TModel, TValue}(FormFieldBuilder{TModel, TValue}, Func{FormController{TModel}, IReadOnlyList{FormOption{TValue}}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field, without <see cref="Nullable{T}"/>.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="options">Computes the choices from the controller of the form.</param>
    /// <returns>The builder.</returns>
    public static FormFieldBuilder<TModel, TValue?> Options<TModel, TValue>(this FormFieldBuilder<TModel, TValue?> field, Func<FormController<TModel>, IReadOnlyList<FormOption<TValue>>> options)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(options);
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue?>)s.Codec!;
            s.OptionsFactory = e => options(e.Form<TModel>()).Select(o => Item(codec.Format(o.Value), o)).ToList();
        });
    }

    /// <summary>Computes the options of a column for each row, for example to offer the sizes of the product chosen in the same row. The options are computed again on every render.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TItem">The type of a row.</typeparam>
    /// <typeparam name="TValue">The type of the value of the column.</typeparam>
    /// <param name="column">The column builder.</param>
    /// <param name="options">Computes the choices from the row and the controller of the form.</param>
    /// <returns>The builder.</returns>
    public static FormCellBuilder<TModel, TItem, TValue> Options<TModel, TItem, TValue>(this FormCellBuilder<TModel, TItem, TValue> column, Func<FormRow<TItem>, FormController<TModel>, IReadOnlyList<FormOption<TValue>>> options)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(options);
        return column.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.OptionsFactory = e => ToItems(codec, options(e.Row<TItem>(), e.Form<TModel>()));
        });
    }

    /// <summary>Computes the options of an optional column for each row. See <see cref="Options{TModel, TItem, TValue}(FormCellBuilder{TModel, TItem, TValue}, Func{FormRow{TItem}, FormController{TModel}, IReadOnlyList{FormOption{TValue}}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TItem">The type of a row.</typeparam>
    /// <typeparam name="TValue">The type of the value of the column, without <see cref="Nullable{T}"/>.</typeparam>
    /// <param name="column">The column builder.</param>
    /// <param name="options">Computes the choices from the row and the controller of the form.</param>
    /// <returns>The builder.</returns>
    public static FormCellBuilder<TModel, TItem, TValue?> Options<TModel, TItem, TValue>(this FormCellBuilder<TModel, TItem, TValue?> column, Func<FormRow<TItem>, FormController<TModel>, IReadOnlyList<FormOption<TValue>>> options)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(options);
        return column.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue?>)s.Codec!;
            s.OptionsFactory = e => options(e.Row<TItem>(), e.Form<TModel>()).Select(o => Item(codec.Format(o.Value), o)).ToList();
        });
    }

    /// <summary>Loads the options, for a list that lives in a database or behind an API. The load starts when the field is shown, and the field says that it is loading or that the load failed, with a button to try again. Name the fields the load reads with <c>DependsOn</c>: a change of one of them loads the options for its new value and, once they are there, empties the field when they do not offer what it holds (a text field with suggestions keeps its text). The options are kept for each set of those values, so a value chosen again loads nothing.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="load">Loads the choices, given the controller of the form and a token that is cancelled when other options are wanted or the form is gone.</param>
    /// <returns>The builder.</returns>
    /// <example><code>
    /// var country = s.Field(m =&gt; m.Country, f =&gt; f.Options(countries));
    /// s.Field(m =&gt; m.City, f =&gt; f
    ///     .OptionsAsync(async (c, ct) =&gt; await api.GetCitiesAsync(c.Get(country), ct))
    ///     .DependsOn(country));
    /// </code></example>
    public static FormFieldBuilder<TModel, TValue> OptionsAsync<TModel, TValue>(this FormFieldBuilder<TModel, TValue> field, Func<FormController<TModel>, CancellationToken, ValueTask<IReadOnlyList<FormOption<TValue>>>> load)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(load);
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.OptionsLoader = async (e, ct) => ToItems(codec, await load(e.Form<TModel>(), ct));
        });
    }

    /// <summary>Loads the options of an optional field. See <see cref="OptionsAsync{TModel, TValue}(FormFieldBuilder{TModel, TValue}, Func{FormController{TModel}, CancellationToken, ValueTask{IReadOnlyList{FormOption{TValue}}}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field, without <see cref="Nullable{T}"/>.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="load">Loads the choices, given the controller of the form and a token that is cancelled when other options are wanted or the form is gone.</param>
    /// <returns>The builder.</returns>
    public static FormFieldBuilder<TModel, TValue?> OptionsAsync<TModel, TValue>(this FormFieldBuilder<TModel, TValue?> field, Func<FormController<TModel>, CancellationToken, ValueTask<IReadOnlyList<FormOption<TValue>>>> load)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(load);
        return field.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue?>)s.Codec!;
            s.OptionsLoader = async (e, ct) => (await load(e.Form<TModel>(), ct)).Select(o => Item(codec.Format(o.Value), o)).ToList();
        });
    }

    /// <summary>Loads the options of a column for each row, for example the sizes of the product chosen in the same row. Name the cells of the row the load reads with <c>DependsOnColumns</c>, and the fields outside the list with <c>DependsOn</c>: rows with the same values share one load. See <see cref="OptionsAsync{TModel, TValue}(FormFieldBuilder{TModel, TValue}, Func{FormController{TModel}, CancellationToken, ValueTask{IReadOnlyList{FormOption{TValue}}}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TItem">The type of a row.</typeparam>
    /// <typeparam name="TValue">The type of the value of the column.</typeparam>
    /// <param name="column">The column builder.</param>
    /// <param name="load">Loads the choices, given the row, the controller of the form and a token that is cancelled when other options are wanted or the form is gone.</param>
    /// <returns>The builder.</returns>
    public static FormCellBuilder<TModel, TItem, TValue> OptionsAsync<TModel, TItem, TValue>(this FormCellBuilder<TModel, TItem, TValue> column, Func<FormRow<TItem>, FormController<TModel>, CancellationToken, ValueTask<IReadOnlyList<FormOption<TValue>>>> load)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(load);
        return column.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.OptionsLoader = async (e, ct) => ToItems(codec, await load(e.Row<TItem>(), e.Form<TModel>(), ct));
        });
    }

    /// <summary>Loads the options of an optional column for each row. See <see cref="OptionsAsync{TModel, TItem, TValue}(FormCellBuilder{TModel, TItem, TValue}, Func{FormRow{TItem}, FormController{TModel}, CancellationToken, ValueTask{IReadOnlyList{FormOption{TValue}}}})"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TItem">The type of a row.</typeparam>
    /// <typeparam name="TValue">The type of the value of the column, without <see cref="Nullable{T}"/>.</typeparam>
    /// <param name="column">The column builder.</param>
    /// <param name="load">Loads the choices, given the row, the controller of the form and a token that is cancelled when other options are wanted or the form is gone.</param>
    /// <returns>The builder.</returns>
    public static FormCellBuilder<TModel, TItem, TValue?> OptionsAsync<TModel, TItem, TValue>(this FormCellBuilder<TModel, TItem, TValue?> column, Func<FormRow<TItem>, FormController<TModel>, CancellationToken, ValueTask<IReadOnlyList<FormOption<TValue>>>> load)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(load);
        return column.ChoiceKind().Add(s =>
        {
            var codec = (FormCodec<TValue?>)s.Codec!;
            s.OptionsLoader = async (e, ct) => (await load(e.Row<TItem>(), e.Form<TModel>(), ct)).Select(o => Item(codec.Format(o.Value), o)).ToList();
        });
    }

    /// <summary>Renders a choice field as a radio group.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsRadio<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.Radio);
    }

    /// <summary>Renders a choice field as a text input that suggests the option labels.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <returns>The builder.</returns>
    public static TBuilder AsAutoComplete<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.SetKind(FormFieldKind.AutoComplete);
    }

    /// <summary>Turns text typed by the user into a new option, which the components offer as a create button under the control.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The type of the value of the field.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="create">Receives the trimmed text and returns the new option, or <c>null</c> to refuse it.</param>
    /// <returns>The builder.</returns>
    public static TBuilder OnCreateOption<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, Func<string, FormOption<TValue>?> create)
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(create);
        return field.Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.OnCreateOption = text => create(text) is { } option ? Item(codec.Format(option.Value), option) : null;
        });
    }

    /// <summary>Sets the accepted files of a file field, in the syntax of the HTML <c>accept</c> attribute: extensions (<c>.png</c>), content types (<c>image/png</c>) and wildcards (<c>image/*</c>). Validation checks it too. It is not a security check: the name and the content type come from the browser, so check the content on the server.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="accept">The accepted files.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Accept<TModel, TBuilder>(this FormFieldBuilderBase<TModel, FormFileValue?, TBuilder> field, string accept)
        where TBuilder : FormFieldBuilderBase<TModel, FormFileValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.Accept = accept);
    }

    /// <summary>Sets the accepted files of a field that takes several files. See <see cref="Accept{TModel, TBuilder}(FormFieldBuilderBase{TModel, FormFileValue, TBuilder}, string)"/>.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The collection of files.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="accept">The accepted files.</param>
    /// <returns>The builder.</returns>
    public static TBuilder Accept<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, string accept)
        where TValue : IEnumerable<FormFileValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.Accept = accept);
    }

    /// <summary>Sets the largest accepted size in bytes of each file of a file field. Files are read into memory when chosen, so this is also the most memory one file takes.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="bytes">The largest size in bytes.</param>
    /// <returns>The builder.</returns>
    public static TBuilder MaxFileSize<TModel, TBuilder>(this FormFieldBuilderBase<TModel, FormFileValue?, TBuilder> field, long bytes)
        where TBuilder : FormFieldBuilderBase<TModel, FormFileValue?, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.MaxFileSize = bytes);
    }

    /// <summary>Sets the largest accepted size in bytes of each file of a field that takes several files.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The collection of files.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="bytes">The largest size in bytes.</param>
    /// <returns>The builder.</returns>
    public static TBuilder MaxFileSize<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, long bytes)
        where TValue : IEnumerable<FormFileValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Add(s => s.MaxFileSize = bytes);
    }

    /// <summary>Sets the most files a field that takes several files accepts. Validation checks it, and when the user chooses more the components read none of them.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The collection of files.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="count">The most files, at least 1.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public static TBuilder MaxFiles<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, int count)
        where TValue : IEnumerable<FormFileValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return field.Add(s => s.MaxFiles = count);
    }

    /// <summary>Sets the largest total size in bytes of the files of a field that takes several files. Validation checks it, and the components stop reading the files of a choice once their sizes add up above it, so it bounds the memory the field takes.</summary>
    /// <typeparam name="TModel">The model the form is declared for.</typeparam>
    /// <typeparam name="TValue">The collection of files.</typeparam>
    /// <typeparam name="TBuilder">The builder of the field or of the column.</typeparam>
    /// <param name="field">The field builder.</param>
    /// <param name="bytes">The largest total size in bytes, at least 1.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytes"/> is less than 1.</exception>
    public static TBuilder MaxTotalBytes<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field, long bytes)
        where TValue : IEnumerable<FormFileValue>
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentOutOfRangeException.ThrowIfLessThan(bytes, 1);
        return field.Add(s => s.MaxTotalBytes = bytes);
    }

    // Giving options makes a field a select list, unless another kind of choice control was asked for.
    internal static TBuilder ChoiceKind<TModel, TValue, TBuilder>(this FormFieldBuilderBase<TModel, TValue, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder> =>
        field.ExplicitKind is null ? field.SetKind(FormFieldKind.Select) : (TBuilder)field;

    internal static List<FormOptionItem> ToItems<TValue>(FormCodec<TValue> codec, IEnumerable<FormOption<TValue>> options) =>
        options.Select(o => Item(codec.Format(o.Value), o)).ToList();

    internal static FormOptionItem Item<TValue>(string? value, FormOption<TValue> option) =>
        new(value ?? "", option.Label, option.Description, option.Group, option.Icon, option.Disabled);
}
