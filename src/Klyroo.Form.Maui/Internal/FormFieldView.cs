namespace Klyroo.Form.Maui;

/// <summary>
/// A field with the control of its kind: the label with its required mark, the hint, the description, the control, the pending check, the way to create an option, why the field is disabled, the
/// help and the error. A cell of a repeatable list is a smaller field, without the way to create an option and the reset button.
/// </summary>
internal sealed class FormFieldView : FormNodeView
{
    private readonly FormSlot _slot;
    private readonly FormControl _control;
    private readonly KlyFormField _field;
    private readonly VerticalStackLayout _root = new() { Spacing = 6 };
    // The line of a field with asynchronous rules is always in the layout and only shown while a check runs, so starting or ending a check never moves
    // what is below the field (a button tapped as the field is left would move under the finger).
    private readonly HorizontalStackLayout _pending = new() { Spacing = 8, IsVisible = false, Opacity = 0 };
    private readonly ActivityIndicator _spinner = new() { WidthRequest = 14, HeightRequest = 14, VerticalOptions = LayoutOptions.Center };
    private readonly Label _pendingText = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    // Why a list of choices is empty: its options load, or could not be loaded. Null for a field whose options are in the schema.
    private readonly HorizontalStackLayout? _options;
    private readonly ActivityIndicator? _optionsSpinner;
    private readonly Label? _optionsText;
    private readonly KlyButton? _optionsRetry;
    private bool _optionsFailed;
    private readonly Label _disabledReason = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly KlyButton _reset = new() { Variant = KlyButtonVariant.Link, Size = KlySize.Xs, HorizontalOptions = LayoutOptions.End, IsVisible = false };
    private readonly Grid? _create;
    private readonly KlyInput? _createInput;
    private readonly KlyButton? _createButton;

    public FormFieldView(FormContext context, FieldNode node, FormSlot? slot)
        : base(context, node)
    {
        var engine = context.Engine;
        _slot = slot ?? NewSlot(engine, node);
        _slot.Enter = () => Context.Enter?.Invoke();
        IsCell = _slot.IsCell;
        _control = FormControlFactory.Create(context, _slot);

        _field = new KlyFormField { Content = _control.Root };
        if (IsCell) _field.Size = KlySize.Sm;
        _field.Hint = node.Hint;
        _field.Description = node.Description;
        _field.Help = node.Help;
        _field.AutomationId = _slot.Id + "-field";
        _root.Add(_field);

        if (node.OptionsLoader is not null)
        {
            _optionsSpinner = new ActivityIndicator { WidthRequest = 14, HeightRequest = 14, VerticalOptions = LayoutOptions.Center };
            _optionsText = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
            _optionsText.VerticalOptions = LayoutOptions.Center;
            _optionsRetry = new KlyButton { Variant = KlyButtonVariant.Link, Size = KlySize.Xs, VerticalOptions = LayoutOptions.Center };
            _optionsRetry.Clicked += (_, _) => _ = _slot.ReloadOptionsAsync();
            _options = new HorizontalStackLayout { Spacing = 8, IsVisible = false, Children = { _optionsSpinner, _optionsText, _optionsRetry } };
            _root.Add(_options);
        }

        if (!IsCell || node.AsyncValidators is { Count: > 0 })
        {
            _pending.IsVisible = node.AsyncValidators is { Count: > 0 };
            _pending.Add(_spinner);
            _pending.Add(_pendingText);
            _root.Add(_pending);
        }

        if (!IsCell && node.OnCreateOption is not null && node.Kind is FormFieldKind.Select or FormFieldKind.AutoComplete)
        {
            _createInput = new KlyInput { ReturnType = ReturnType.Done };
            _createButton = new KlyButton { Variant = KlyButtonVariant.Soft, Color = KlyColor.Neutral, VerticalOptions = LayoutOptions.Center };
            _create = new Grid { ColumnSpacing = 6, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            _create.Add(_createInput, 0);
            _create.Add(_createButton, 1);
            _createInput.TextChanged += (_, _) => UpdateCreate();
            _createInput.Completed += (_, _) => CreateOption();
            _createButton.Clicked += (_, _) => CreateOption();
            _root.Add(_create);
        }

        if (!IsCell || !string.IsNullOrEmpty(node.DisabledReason)) _root.Add(_disabledReason);
        if (!IsCell)
        {
            _reset.Clicked += (_, _) => Context.Engine.ResetField(Node.Key);
            _root.Add(_reset);
        }

        Content = _root;
        context.RegisterTarget(_slot.Id, _control.Focus, this);
    }

    public bool IsCell { get; }

    public FormSlot Slot => _slot;

    public FormControl Control => _control;

    public KlyFormField Field => _field;

    public KlyButton ResetButton => _reset;

    public KlyInput? CreateInput => _createInput;

    public KlyButton? CreateButton => _createButton;

    public bool IsPending => _pending.Opacity > 0;

    /// <summary>The line that shows a check in progress: in the layout of a field with asynchronous rules whether a check runs or not.</summary>
    public View PendingLine => _pending;

    /// <summary>The line that says that the options load or could not be loaded, for the tests.</summary>
    public (View? Line, Label? Text, KlyButton? Retry) OptionsLine => (_options, _optionsText, _optionsRetry);

    public Label DisabledReason => _disabledReason;

    /// <summary>The label is the text of the checkbox and of the switch, which have no label above them.</summary>
    private static bool HasInlineLabel(FormFieldKind kind) => kind is FormFieldKind.Checkbox or FormFieldKind.Switch;

    public override void Refresh()
    {
        var texts = FormTexts.Current;
        var showLabel = !string.IsNullOrEmpty(Node.Label) && !HasInlineLabel(Node.Kind);
        var required = _slot.Required;
        var error = _slot.Error;
        _control.Refresh();

        _field.Label = showLabel ? Node.Label : null;
        _field.Required = showLabel && required;
        _field.Error = error;

        var validating = _slot.Validating;
        _pending.Opacity = validating ? 1 : 0;
        _spinner.IsRunning = validating;
        _pendingText.Text = texts.Checking;
        // Hidden from screen readers while no check runs: the line is only kept for its height.
        AutomationProperties.SetIsInAccessibleTree(_pending, validating);
        SemanticProperties.SetDescription(_pending, validating ? texts.Checking : null);

        RefreshOptions(texts);

        var disabled = _slot.Disabled;
        // The list says why it is disabled itself: its cells only say why they are.
        _disabledReason.IsVisible = disabled && !string.IsNullOrEmpty(Node.DisabledReason) && !_slot.DisabledByList;
        _disabledReason.Text = _disabledReason.IsVisible ? "🔒 " + Node.DisabledReason : null;
        if (IsCell) return;

        _reset.Text = texts.Reset;
        _reset.IsVisible = Node.DirtyCheck && Node.Compute is null && Context.Engine.IsFieldDirty(Node.Key);
        if (_create is not null)
        {
            _createInput!.Placeholder = texts.NewOption;
            _createInput.AccessibleName = texts.NewOptionFor(Node.Label ?? Node.Key);
            _createButton!.Text = texts.Create;
            _createInput.IsEnabled = !disabled;
            UpdateCreate();
        }
    }

    private void RefreshOptions(FormTexts texts)
    {
        if (_options is null) return;
        var loading = _slot.LoadingOptions;
        var failed = !loading && _slot.OptionsError is not null;
        _options.IsVisible = failed || (loading && _slot.Options.Count == 0);
        _optionsSpinner!.IsVisible = loading;
        _optionsSpinner.IsRunning = loading;
        _optionsText!.Text = loading ? texts.LoadingOptions : failed ? texts.OptionsFailed : null;
        _optionsText.SetThemeColor(Label.TextColorProperty, failed ? KlyMauiTheme.Resolve(KlyColor.Error).Text : KlyMauiTheme.TextMuted);
        _optionsRetry!.Text = texts.RetryOptions;
        _optionsRetry.IsVisible = failed;
        if (failed && !_optionsFailed) FormUi.Announce(texts.OptionsFailed);
        _optionsFailed = failed;
    }

    private void UpdateCreate()
    {
        if (_createButton is null) return;
        _createButton.IsEnabled = !_slot.Disabled && !string.IsNullOrWhiteSpace(_createInput!.Text);
    }

    /// <summary>Asks the schema to make the option from the typed text, as the Create button does, and selects it.</summary>
    internal void CreateOption()
    {
        if (_createInput is null || _slot.Disabled) return;
        if (Context.Engine.CreateFieldOption(Node, _createInput.Text ?? "") is not null) _createInput.Text = "";
    }

    private static FormSlot NewSlot(FormEngine engine, FieldNode node) => new(
        engine,
        node,
        FormUi.Id(engine, node.Key),
        isCell: false,
        value: () => engine.GetValue(node.Key),
        set: v => engine.SetValue(node.Key, v),
        commit: v => engine.SetValue(node.Key, v, markTouched: true),
        blur: () => engine.MarkTouched(node.Key),
        error: () => engine.GetError(node.Key),
        disabled: () => engine.IsFieldDisabled(node),
        required: () => engine.IsFieldRequired(node),
        validating: () => engine.IsValidating(node.Key));
}

/// <summary>A repeatable list of rows: a titled box with an Add button, and a row per item with the controls of its columns and a button that removes it.</summary>
internal sealed class FormArrayView : FormNodeView
{
    private readonly KlyCard _card = new() { Padding = new Thickness(14) };
    private readonly Label _label = FormUi.NewLabel(14, KlyMauiTheme.TextHighlighted, FontAttributes.Bold);
    private readonly Label _hint = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly KlyButton _reset = new() { Variant = KlyButtonVariant.Link, Size = KlySize.Xs, IsVisible = false };
    private readonly KlyButton _add = new() { Variant = KlyButtonVariant.Soft, Color = KlyColor.Neutral, Size = KlySize.Sm };
    private readonly Label _description = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _empty = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly VerticalStackLayout _rows = new() { Spacing = 8 };
    private readonly Label _disabledReason = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _help = FormUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _error = FormUi.NewLabel(12, KlyMauiTheme.Resolve(KlyColor.Error).Text, FontAttributes.Bold);
    private readonly List<RowView> _items = [];

    public FormArrayView(FormContext context, FieldNode node)
        : base(context, node)
    {
        _label.Text = node.Label ?? node.Key;
        _hint.Text = node.Hint;
        _hint.IsVisible = !string.IsNullOrEmpty(node.Hint);
        FormUi.Show(_description, node.Description);
        FormUi.Show(_help, node.Help);
        _label.VerticalOptions = LayoutOptions.Center;
        _add.AutomationId = FormUi.Id(context.Engine, node.Key) + "-add";
        _add.Clicked += (_, _) => context.Engine.AddArrayItem(node);
        _reset.Clicked += (_, _) => context.Engine.ResetField(node.Key);

        var actions = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { _hint, _reset, _add } };
        var header = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        header.Add(_label, 0);
        header.Add(actions, 1);

        _card.Content = new VerticalStackLayout { Spacing = 10, Children = { header, _description, _empty, _rows, _disabledReason, _help, _error } };
        Content = _card;
        SemanticProperties.SetDescription(_card, node.Label ?? node.Key);
    }

    public KlyButton AddButton => _add;

    public KlyButton ResetButton => _reset;

    public KlyCard Card => _card;

    public Label EmptyLabel => _empty;

    public Label ErrorLabel => _error;

    /// <summary>The row views, for the tests.</summary>
    public IReadOnlyList<(Grid Row, IReadOnlyList<FormFieldView> Cells, FormIconButton Remove)> Rows => ((Grid, IReadOnlyList<FormFieldView>, FormIconButton)[])[.. _items.Select(i => (i.Layout, i.Shown, i.Remove))];

    public override void Refresh()
    {
        var engine = Context.Engine;
        var texts = FormTexts.Current;
        var field = Node;
        var items = engine.GetArrayItems(field.Key);
        var error = engine.GetError(field.Key);
        var required = engine.IsFieldRequired(field);
        var disabled = engine.IsFieldDisabled(field);

        _label.FormattedText = null;
        _label.Text = (field.Label ?? field.Key) + (required ? " *" : "");
        _card.SetStroke(error is null ? KlyMauiTheme.Border : KlyMauiTheme.Resolve(KlyColor.Error).Fill);
        _reset.Text = texts.Reset;
        _reset.IsVisible = field.DirtyCheck && engine.IsFieldDirty(field.Key);
        _add.Text = "+ " + (field.AddItemLabel ?? texts.AddItem);
        _add.IsEnabled = !disabled;
        _empty.Text = texts.NoItemsYet;
        _empty.HorizontalTextAlignment = TextAlignment.Center;
        _empty.IsVisible = items.Count == 0;
        _disabledReason.IsVisible = disabled && !string.IsNullOrEmpty(field.DisabledReason);
        _disabledReason.Text = _disabledReason.IsVisible ? "🔒 " + field.DisabledReason : null;
        FormUi.Show(_error, error);

        PlaceRows(items);
        foreach (var row in _items)
        {
            // The conditions of the columns are asked for each row.
            var scope = new FormScope(engine, field.Key, row.Cells);
            var visible = FormEngine.Columns(field).Where(c => c.Kind != FormFieldKind.Hidden && engine.ShouldRenderField(c, scope)).ToList();
            row.Show(visible.Select(c => row.Views.TryGetValue(c, out var view) ? view : row.Views[c] = NewCell(c, scope, row.Index)).ToList());
            row.Remove.SetDescription(texts.RemoveItem(row.Index + 1));
            row.Remove.IsEnabled = !disabled;
            foreach (var cell in row.Shown) cell.Refresh();
        }
    }

    // Makes the row views follow the rows. A row that keeps its position keeps its view, with the focus and the text in it; the ids of the controls name
    // the position, so a row that moved gets a new one.
    private void PlaceRows(IReadOnlyList<Dictionary<string, object?>> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (i < _items.Count && ReferenceEquals(_items[i].Cells, items[i])) continue;
            var view = NewRow(items[i], i);
            if (i < _items.Count)
            {
                _items[i] = view;
                _rows.Children[i] = view.Frame;
            }
            else
            {
                _items.Add(view);
                _rows.Add(view.Frame);
            }
        }
        while (_items.Count > items.Count)
        {
            _items.RemoveAt(_items.Count - 1);
            _rows.Children.RemoveAt(_rows.Children.Count - 1);
        }
    }

    private RowView NewRow(Dictionary<string, object?> cells, int index)
    {
        var grid = new FormGrid(Context.Columns, Context.CompactWidth, spacing: 8);
        var remove = new FormIconButton(KlyIconNames.Close, FormTexts.Current.RemoveItem(index + 1), KlyMauiTheme.Resolve(KlyColor.Error).Text) { VerticalOptions = LayoutOptions.Start };
        remove.Clicked += (_, _) => Context.Engine.RemoveArrayItem(Node.Key, Context.Engine.IndexOfRow(Node.Key, cells));
        var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(8), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        row.Add(grid, 0);
        row.Add(remove, 1);
        var frame = new Border { StrokeThickness = 1, Content = row };
        frame.SetRadius(KlyMauiTheme.RadiusOf(1));
        frame.SetStroke(KlyMauiTheme.Border);
        return new RowView(cells, index, frame, row, grid, remove);
    }

    // The writes find the row by its object, so an event that arrives after the rows changed places reaches the right one.
    private FormFieldView NewCell(FieldNode child, FormScope scope, int index)
    {
        var engine = Context.Engine;
        var field = Node;
        var cells = scope.Cells!;
        return new FormFieldView(Context, child, new FormSlot(
            engine,
            child,
            FormUi.Id(engine, $"{field.Key}-{index}-{child.Key}"),
            isCell: true,
            value: () => cells.GetValueOrDefault(child.Key),
            set: v => engine.SetArrayItemValue(field.Key, engine.IndexOfRow(field.Key, cells), child.Key, v),
            commit: v => engine.SetArrayItemValue(field.Key, engine.IndexOfRow(field.Key, cells), child.Key, v, markTouched: true),
            blur: () => engine.MarkArrayItemTouched(field.Key, engine.IndexOfRow(field.Key, cells), child.Key),
            error: () => engine.GetArrayItemError(field.Key, engine.IndexOfRow(field.Key, cells), child.Key),
            disabled: () => engine.IsFieldDisabled(field) || engine.IsFieldDisabled(child, scope),
            required: () => engine.IsFieldRequired(child, scope),
            validating: () => engine.IsCellValidating(field.Key, cells, child.Key))
        {
            Scope = scope,
            List = field,
        });
    }

    private sealed record RowView(Dictionary<string, object?> Cells, int Index, Border Frame, Grid Layout, FormGrid Grid, FormIconButton Remove)
    {
        // The view of every column shown so far: a cell that is hidden and comes back finds its control again.
        public Dictionary<FieldNode, FormFieldView> Views { get; } = [];

        public IReadOnlyList<FormFieldView> Shown { get; private set; } = [];

        public void Show(IReadOnlyList<FormFieldView> views)
        {
            Shown = views;
            Grid.SetItems(((View View, int Span)[])[.. views.Select(v => ((View)v, v.Node.Span))]);
        }
    }
}
