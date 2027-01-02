using System.Text.Json;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace Klyroo.Form;

// A field of a form, or a cell of a repeatable list, as IFormFieldAccess, over the engine: both controllers hand these out.
internal abstract class FieldAccess(FormEngine engine, FieldNode node) : IFormFieldAccess
{
    public static IReadOnlyList<IFormFieldAccess> For(FormEngine engine) =>
        engine.AllFields
            .Where(IsListed)
            .Select(f => (IFormFieldAccess)(FormEngine.IsList(f) ? new ListAccess(engine, f) : new ValueAccess(engine, f)))
            .ToList();

    // The fields a person fills in.
    protected static bool IsListed(FieldNode field) => !FormEngine.IsStateless(field.Kind) && field.Kind != FormFieldKind.Hidden;

    protected static bool IsSensitive(FieldNode field) => field.Kind is FormFieldKind.Password or FormFieldKind.OneTimeCode;

    protected FormEngine Engine => engine;

    protected FieldNode Node => node;

    public string Key => node.Key;

    public FormFieldKind Kind => node.Kind;

    public string Label => node.Label ?? node.Key;

    public bool Sensitive => IsSensitive(node);

    public abstract bool IsHidden { get; }

    public abstract bool IsOffPage { get; }

    public abstract bool IsDisabled { get; }

    public abstract bool IsRequired { get; }

    public abstract bool IsDirty { get; }

    public abstract bool IsValidating { get; }

    public abstract string? Error { get; }

    public abstract IReadOnlyList<FormOptionItem> Options { get; }

    protected abstract object? Value { get; }

    // Stores a value as a person would type it, or says why it cannot.
    protected abstract FormWriteResult Store(object? value);

    public abstract void Reset();

    public virtual void WriteValue(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (Sensitive) writer.WriteNullValue();
        else FormDraft.WriteValue(writer, Value);
    }

    public FormWriteResult TrySet(JsonElement value)
    {
        if (node.Compute is not null) return FormWriteResult.Fail($"\"{node.Key}\" is computed from other fields: change those.");
        var options = Options;
        if (IsLoadingOptions) return FormWriteResult.Fail($"the options of \"{node.Key}\" are still loading: try again in a moment.");
        // A typed field reads the JSON through its codec, which also checks the value against the type; a dynamic field only has the kind rules.
        var read = node.JsonReader is { } reader
            ? reader(value, node, options, out var control, out var reason)
            : FormJsonCoercion.TryCoerce(node, options, value, out control, out reason);
        return read ? Store(control) : FormWriteResult.Fail(reason ?? "the value does not fit the field.");
    }

    public virtual FormWriteResult Clear() => node.Compute is null
        ? Store(FormJsonCoercion.EmptyValue(node))
        : FormWriteResult.Fail($"\"{node.Key}\" is computed from other fields: change those.");

    protected abstract bool IsLoadingOptions { get; }

    public FormWriteResult Toggle() => node.Kind is FormFieldKind.Checkbox or FormFieldKind.Switch
        ? Store(!(FormValueConverter.TryConvert<bool>(Value, out var on) && on))
        : FormWriteResult.Fail($"\"{node.Key}\" is not a checkbox or a switch.");

    protected static bool IsOnCurrentStep(FormEngine engine, FieldNode field) =>
        !engine.IsStepped || engine.CurrentStep is not { } step || Leaves(step.Fields).Contains(field);

    private static IEnumerable<FieldNode> Leaves(IEnumerable<FieldNode> fields)
    {
        foreach (var f in fields)
        {
            if (f.Kind == FormFieldKind.Tabs)
            {
                foreach (var tab in f.Tabs ?? []) foreach (var child in Leaves(tab.Fields)) yield return child;
            }
            else if (FormEngine.IsContainer(f.Kind))
            {
                foreach (var child in Leaves(f.Fields ?? [])) yield return child;
            }
            else
            {
                yield return f;
            }
        }
    }

    private class ValueAccess(FormEngine engine, FieldNode node) : FieldAccess(engine, node)
    {
        public override bool IsHidden => !Engine.ActiveFields.Contains(Node);

        public override bool IsOffPage => !IsOnCurrentStep(Engine, Node);

        public override bool IsDisabled => Engine.IsFieldDisabled(Node);

        public override bool IsRequired => Engine.IsFieldRequired(Node);

        public override bool IsDirty => Engine.IsFieldDirty(Node.Key);

        public override bool IsValidating => Engine.IsValidating(Node.Key);

        public override string? Error => Engine.GetError(Node.Key);

        public override IReadOnlyList<FormOptionItem> Options => Engine.GetFieldOptions(Node);

        protected override bool IsLoadingOptions => Engine.IsLoadingOptions(Node, Engine);

        protected override object? Value => Engine.GetValue(Node.Key);

        protected override FormWriteResult Store(object? value)
        {
            Engine.SetValue(Node.Key, value, markTouched: true);
            return FormWriteResult.Success;
        }

        public override void Reset() => Engine.ResetField(Node.Key);
    }

    private sealed class ListAccess(FormEngine engine, FieldNode node) : ValueAccess(engine, node), IFormListFieldAccess
    {
        private IReadOnlyList<Row> Rows => Engine.GetArrayItems(Node.Key);

        public int RowCount => Rows.Count;

        public FormWriteResult AddRow()
        {
            Engine.AddArrayItem(Node);
            return FormWriteResult.Success;
        }

        public FormWriteResult RemoveRow(int row)
        {
            if (Missing(row) is { } reason) return FormWriteResult.Fail(reason);
            Engine.RemoveArrayItem(Node.Key, row);
            return FormWriteResult.Success;
        }

        public FormWriteResult MoveRow(int from, int to)
        {
            if ((Missing(from) ?? Missing(to)) is { } reason) return FormWriteResult.Fail(reason);
            Engine.MoveArrayItem(Node.Key, from, to);
            return FormWriteResult.Success;
        }

        public IReadOnlyList<IFormFieldAccess> GetCells(int row)
        {
            var rows = Rows;
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, rows.Count);
            return Columns.Select(c => (IFormFieldAccess)new CellAccess(Engine, Node, rows[row], c)).ToList();
        }

        private IEnumerable<FieldNode> Columns => FormEngine.Columns(Node).Where(IsListed);

        // The rows, without what a person must not read back.
        public override void WriteValue(Utf8JsonWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WriteStartArray();
            foreach (var row in Rows)
            {
                writer.WriteStartObject();
                foreach (var column in Columns)
                {
                    writer.WritePropertyName(column.Key);
                    FormDraft.WriteValue(writer, IsSensitive(column) ? null : row.GetValueOrDefault(column.Key));
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }

        public override FormWriteResult Clear() => FormWriteResult.Fail($"\"{Node.Key}\" is a repeatable list with no value to clear: remove its rows one by one.");

        private string? Missing(int row) => row >= 0 && row < RowCount ? null
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"{Node.Key}\" has no row {row}: it has {RowCount}, counted from 0.");
    }

    // A cell. It stands for its row and not for a position, as FormRow does.
    private sealed class CellAccess(FormEngine engine, FieldNode list, Row row, FieldNode column) : FieldAccess(engine, column)
    {
        private FormScope Scope => new(Engine, list.Key, row);

        private int Index => Engine.IndexOfRow(list.Key, row);

        public override bool IsHidden => !Engine.IsInEffect(new FormEngine.Target(Node, list, row));

        public override bool IsOffPage => !IsOnCurrentStep(Engine, list);

        public override bool IsDisabled => Engine.IsFieldDisabled(list) || Engine.IsFieldDisabled(Node, Scope);

        public override bool IsRequired => Engine.IsFieldRequired(Node, Scope);

        public override bool IsDirty => Index >= 0 && Engine.IsCellDirty(list.Key, row, Node.Key);

        public override bool IsValidating => Engine.IsCellValidating(list.Key, row, Node.Key);

        public override string? Error => Engine.GetArrayItemError(list.Key, Index, Node.Key);

        public override IReadOnlyList<FormOptionItem> Options => Engine.GetFieldOptions(Node, Scope);

        protected override bool IsLoadingOptions => Engine.IsLoadingOptions(Node, Scope);

        protected override object? Value => row.GetValueOrDefault(Node.Key);

        protected override FormWriteResult Store(object? value)
        {
            if (Index is not (>= 0 and var index)) return FormWriteResult.Fail($"the row of \"{Node.Key}\" was removed.");
            Engine.SetArrayItemValue(list.Key, index, Node.Key, value, markTouched: true);
            return FormWriteResult.Success;
        }

        public override void Reset() => Engine.ResetCell(list, row, Node);
    }
}
