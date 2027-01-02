namespace Klyroo.Form;

// What a builder collected: the kind it chose and the settings to apply, in order.
internal interface IFieldSteps
{
    FormFieldKind? ExplicitKind { get; }

    List<Action<FieldSettings>> Steps { get; }
}

/// <summary>The settings a field of the form (<see cref="FormFieldBuilder{TModel, TValue}"/>) and a column of a repeatable list (<see cref="FormCellBuilder{TModel, TItem, TValue}"/>) have in common: the label and the other texts, the kind of control, the default value, the plain rules and the transforms. Write your own setting as an extension method on this type to use it on both. The conditions, and the rules that read more than the value, are on the two builders.</summary>
/// <typeparam name="TModel">The model the form is declared for.</typeparam>
/// <typeparam name="TValue">The type of the value of the field.</typeparam>
/// <typeparam name="TBuilder">The builder itself, which every method returns.</typeparam>
public abstract class FormFieldBuilderBase<TModel, TValue, TBuilder> : IFieldSteps
    where TBuilder : FormFieldBuilderBase<TModel, TValue, TBuilder>
{
    private readonly ICodecSource<TValue> _field;

    private protected FormFieldBuilderBase(ICodecSource<TValue> field) => _field = field;

    List<Action<FieldSettings>> IFieldSteps.Steps => Steps;

    FormFieldKind? IFieldSteps.ExplicitKind => ExplicitKind;

    // The settings, applied in order once the kind of the field is known.
    internal List<Action<FieldSettings>> Steps { get; } = [];

    // The kind a kind-specific method chose, which wins over the one the type of the value gives.
    internal FormFieldKind? ExplicitKind { get; private set; }

    internal FormCodec<TValue> Codec => _field.Codec;

    internal TBuilder Add(Action<FieldSettings> step)
    {
        Steps.Add(step);
        return (TBuilder)this;
    }

    internal TBuilder SetKind(FormFieldKind kind, Action<FieldSettings>? more = null)
    {
        ExplicitKind = kind;
        Steps.Add(s =>
        {
            s.Kind = kind;
            more?.Invoke(s);
        });
        return (TBuilder)this;
    }

    /// <summary>Chooses the control by its kind, for a type that has no default one or to replace the default. Prefer the kind-specific methods (<c>AsTextarea</c>, <c>AsSwitch</c>), which exist only for the types they fit.</summary>
    /// <param name="kind">The kind of control.</param>
    /// <returns>The builder.</returns>
    public TBuilder Kind(FormFieldKind kind) => SetKind(kind);

    /// <summary>Makes the control one you provide, for any type of value: a <c>KlyFieldTemplate</c> of the field, or a renderer registered with <c>CustomField&lt;TValue&gt;</c> under <paramref name="key"/>, draws it. The field is stateful like any input: it holds the value you store, is validated with its rules and is part of the model.</summary>
    /// <param name="key">The key of the renderer registered for the whole app, or <c>null</c> when a <c>KlyFieldTemplate</c> draws the control.</param>
    /// <returns>The builder.</returns>
    public TBuilder AsCustom(string? key = null) => SetKind(FormFieldKind.Custom, s => s.CustomKey = key);

    /// <summary>Sets the text of the label shown above the control. The default is the name of the member, split into words.</summary>
    /// <param name="label">The label.</param>
    /// <returns>The builder.</returns>
    public TBuilder Label(string? label) => Add(s => s.Label = label);

    /// <summary>Sets the text shown under the label.</summary>
    /// <param name="description">The description.</param>
    /// <returns>The builder.</returns>
    public TBuilder Description(string? description) => Add(s => s.Description = description);

    /// <summary>Sets the short text shown next to the label.</summary>
    /// <param name="hint">The hint.</param>
    /// <returns>The builder.</returns>
    public TBuilder Hint(string? hint) => Add(s => s.Hint = hint);

    /// <summary>Sets the text shown under the control.</summary>
    /// <param name="help">The help text.</param>
    /// <returns>The builder.</returns>
    public TBuilder Help(string? help) => Add(s => s.Help = help);

    /// <summary>Sets the placeholder of the control. For a choice field it is the text of the empty option.</summary>
    /// <param name="placeholder">The placeholder.</param>
    /// <returns>The builder.</returns>
    public TBuilder Placeholder(string? placeholder) => Add(s => s.Placeholder = placeholder);

    /// <summary>Sets the <c>autocomplete</c> attribute of a text-like control, which tells the browser and password managers what to fill in (<c>email</c>, <c>username</c>, <c>current-password</c>, <c>new-password</c>, <c>postal-code</c>...). Without it the control keeps the attribute of its kind.</summary>
    /// <param name="autocomplete">The value of the attribute, or <c>null</c> for the one of the kind.</param>
    /// <returns>The builder.</returns>
    public TBuilder Autocomplete(string? autocomplete) => Add(s => s.Autocomplete = autocomplete);

    /// <summary>Sets the <c>inputmode</c> attribute of a text-like control, which chooses the keyboard of a phone (<c>email</c>, <c>numeric</c>, <c>decimal</c>, <c>tel</c>, <c>url</c>...). Without it the control keeps the mode of its kind.</summary>
    /// <param name="inputMode">The value of the attribute, or <c>null</c> for the one of the kind.</param>
    /// <returns>The builder.</returns>
    public TBuilder InputMode(string? inputMode) => Add(s => s.InputMode = inputMode);

    /// <summary>Sets the number of columns the field occupies in the grid of the form. Values are clamped between 1 and the column count.</summary>
    /// <param name="span">The number of columns.</param>
    /// <returns>The builder.</returns>
    public TBuilder Span(int span) => Add(s => s.Span = span);

    /// <summary>Makes the field required, or not.</summary>
    /// <param name="required"><c>true</c> to require a value.</param>
    /// <param name="message">The error shown when the value is missing; the localized message of the form when <c>null</c>.</param>
    /// <returns>The builder.</returns>
    public TBuilder Required(bool required = true, string? message = null) => Add(s =>
    {
        s.Required = required;
        if (message is not null) s.RequiredMessage = message;
    });

    /// <summary>Renders the control disabled. This only affects rendering: a disabled field is still validated and written to the model.</summary>
    /// <param name="disabled"><c>true</c> to disable the field.</param>
    /// <param name="reason">Text shown under the control to say why it is disabled.</param>
    /// <returns>The builder.</returns>
    public TBuilder Disabled(bool disabled = true, string? reason = null) => Add(s =>
    {
        s.Disabled = disabled;
        if (reason is not null) s.DisabledReason = reason;
    });

    /// <summary>Names the fields this field's rules read, so a change of one of them validates this field again once it was touched. A confirmation field depends on the password it repeats. The options of <c>OptionsAsync</c> are loaded for the values of these fields, and again when one changes.</summary>
    /// <param name="items">The fields this one depends on.</param>
    /// <returns>The builder.</returns>
    public TBuilder DependsOn(params FormItem<TModel>[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var keys = items.Select(i => i.Key).ToArray();
        return Add(s => s.DependsOn = [.. s.DependsOn ?? [], .. keys]);
    }

    /// <summary>Sets the value the field starts with when the model does not give one.</summary>
    /// <param name="value">The initial value.</param>
    /// <returns>The builder.</returns>
    public TBuilder Default(TValue value) => Add(s => s.DefaultValue = ((FormCodec<TValue>)s.Codec!).ToControl(value));

    /// <summary>Computes the value the field starts with from the controller. On a column it fills the cell of a new row.</summary>
    /// <param name="factory">Computes the value, given the controller of the form.</param>
    /// <returns>The builder.</returns>
    public TBuilder Default(Func<FormController<TModel>, TValue> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.DefaultFactory = e => codec.ToControl(factory(((FormScope)e).Form<TModel>()));
        });
    }

    /// <summary>Converts a value from the model into the value held by the form when the form is created or reset. It does not apply to default values or to values set later.</summary>
    /// <param name="transform">The conversion.</param>
    /// <returns>The builder.</returns>
    public TBuilder TransformInput(Func<TValue, TValue> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.TransformInput = raw => codec.ToControl(transform(codec.FromControlOrDefault(raw)!));
        });
    }

    /// <summary>Converts the value when the model is written, for example to trim a string. The form keeps the untransformed value.</summary>
    /// <param name="transform">The conversion.</param>
    /// <returns>The builder.</returns>
    public TBuilder TransformOutput(Func<TValue, TValue> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.TransformOutput = raw => codec.ToControl(transform(codec.FromControlOrDefault(raw)!));
        });
    }

    /// <summary>Calls <paramref name="onChange"/> with the new value after the value of the field changes by <c>Set</c> or by the user, and after a reset of the field that changes it. It does not run when a whole new state is loaded.</summary>
    /// <param name="onChange">Receives the new value and the controller.</param>
    /// <returns>The builder.</returns>
    public TBuilder OnChange(Action<TValue, FormController<TModel>> onChange)
    {
        ArgumentNullException.ThrowIfNull(onChange);
        return Add(s =>
        {
            var codec = (FormCodec<TValue>)s.Codec!;
            s.Watch = (raw, e) => onChange(codec.FromControlOrDefault(raw)!, e.Form<TModel>());
        });
    }

    /// <summary>Adds a rule: while <paramref name="isValid"/> returns <c>false</c> the field shows <paramref name="message"/>. Rules run in order after the built-in checks, also for an empty value of a field that is not required, and the first failing one sets the error.</summary>
    /// <param name="isValid">Receives the value (the default of the type while the text is not a valid value) and returns <c>true</c> when it is valid.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The builder.</returns>
    public TBuilder Rule(Func<TValue, bool> isValid, string message)
    {
        ArgumentNullException.ThrowIfNull(isValid);
        ArgumentNullException.ThrowIfNull(message);
        return AddRule(message, (value, _) => isValid(value));
    }

    private protected TBuilder AddRule(string message, Func<TValue, FormScope, bool> isValid) => Add(s =>
    {
        var key = "rule" + ((s.Validators?.Count ?? 0) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rule = new ValidatorRule(key, message, (raw, e) => isValid(Codec.FromControlOrDefault(raw)!, e));
        s.Validators = [.. s.Validators ?? [], rule];
    });

    /// <summary>Chooses when the field is validated while the user edits it. The default is <see cref="FormValidationTrigger.Blur"/>.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <returns>The builder.</returns>
    public TBuilder Trigger(FormValidationTrigger trigger) => Add(s => s.Trigger = trigger);

    /// <summary>Shows a clear button once the field has a value.</summary>
    /// <param name="clearable"><c>true</c> to show the button.</param>
    /// <returns>The builder.</returns>
    public TBuilder Clearable(bool clearable = true) => Add(s => s.Clearable = clearable);

    /// <summary>Shows a per-field reset button once the value differs from its initial value.</summary>
    /// <param name="dirtyCheck"><c>true</c> to show the button.</param>
    /// <returns>The builder.</returns>
    public TBuilder DirtyCheck(bool dirtyCheck = true) => Add(s => s.DirtyCheck = dirtyCheck);

    /// <summary>Validates and stores the field but leaves it out of the model write, so the member keeps the value it has.</summary>
    /// <param name="omit"><c>true</c> to leave the field out.</param>
    /// <returns>The builder.</returns>
    public TBuilder OmitFromOutput(bool omit = true) => Add(s => s.OmitFromOutput = omit);

    /// <summary>Decides what an empty input becomes for a string member: <c>null</c> when <c>true</c>, an empty string when <c>false</c>. By default the nullable annotation of the member decides.</summary>
    /// <param name="nullWhenEmpty"><c>true</c> for <c>null</c>, <c>false</c> for an empty string.</param>
    /// <returns>The builder.</returns>
    public TBuilder NullWhenEmpty(bool nullWhenEmpty = true) => Add(s => s.NullWhenEmpty = nullWhenEmpty);

    private protected TBuilder AddRuleAsync(Func<TValue, FormScope, CancellationToken, ValueTask<string?>> validate, TimeSpan? debounce) => Add(s =>
    {
        var key = "async" + ((s.AsyncValidators?.Count ?? 0) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rule = new AsyncValidatorRule(key, (raw, e, ct) => validate(Codec.FromControlOrDefault(raw)!, e, ct))
        {
            Debounce = debounce ?? TimeSpan.FromMilliseconds(300),
        };
        s.AsyncValidators = [.. s.AsyncValidators ?? [], rule];
    });

    private protected TBuilder SetComputed(Func<FormScope, TValue> compute) => Add(s =>
    {
        var codec = (FormCodec<TValue>)s.Codec!;
        s.Compute = e => codec.ToControl(compute(e));
    });

    private protected TBuilder SetRequiredWhen(Func<FormScope, bool> when, string? message) => Add(s =>
    {
        s.RequiredWhen = when;
        if (message is not null) s.RequiredMessage = message;
    });

    private protected TBuilder SetDisabledWhen(Func<FormScope, bool> when, string? reason) => Add(s =>
    {
        s.DisabledWhen = when;
        if (reason is not null) s.DisabledReason = reason;
    });
}
