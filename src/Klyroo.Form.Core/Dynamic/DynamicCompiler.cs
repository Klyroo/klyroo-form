using System.Runtime.CompilerServices;

namespace Klyroo.Form.Dynamic;

// A dynamic schema compiled for the engine. The compilation is cached per schema (a schema is immutable data), so the nodes a controller works on are
// the same objects for every controller of the schema, and a public field can be mapped to its node by reference.
internal sealed class CompiledDynamic
{
    public required FormDefinition Definition { get; init; }

    public required Dictionary<object, object> Nodes { get; init; }

    public FieldNode Node(DynamicFieldSchema field) => (FieldNode?)Nodes.GetValueOrDefault(field) ?? throw new ArgumentException($"The field '{field.Key}' does not belong to the schema of this controller.", nameof(field));

    public SectionNode Node(DynamicSectionSchema section) => (SectionNode?)Nodes.GetValueOrDefault(section) ?? throw new ArgumentException($"The section '{section.Key}' does not belong to the schema of this controller.", nameof(section));
}

internal static class DynamicCompiler
{
    private static readonly ConditionalWeakTable<DynamicFormSchema, CompiledDynamic> Cache = new();

    // How deep containers, tabs and lists may nest. A schema can come from data a user edits: a field that contains itself, or a nesting deeper than any form
    // needs, would otherwise recurse until the stack overflows, which ends the process (the whole server, on Blazor Server) instead of throwing.
    internal const int MaxDepth = 64;

    // The schema objects on the path from the root to the one being compiled, to tell a cycle from an object used in two places.
    private sealed class Walk
    {
        public Dictionary<object, object> Nodes { get; } = new(ReferenceEqualityComparer.Instance);

        public HashSet<object> Path { get; } = new(ReferenceEqualityComparer.Instance);

        public void Enter(object item, string key)
        {
            if (Path.Count >= MaxDepth)
            {
                throw new ArgumentException($"The schema nests fields more than {MaxDepth} levels deep, at '{key}'.", "schema");
            }
            if (!Path.Add(item))
            {
                throw new ArgumentException($"The schema contains '{key}' inside itself.", "schema");
            }
        }

        public void Leave(object item) => Path.Remove(item);
    }

    public static CompiledDynamic Compile(DynamicFormSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return Cache.GetValue(schema, Build);
    }

    private static DynamicFormController Owner(FormEngine engine) => (DynamicFormController)engine.Owner!;

    private static CompiledDynamic Build(DynamicFormSchema schema)
    {
        var walk = new Walk();
        var nodes = walk.Nodes;
        var definition = new FormDefinition
        {
            Source = schema,
            FormKey = schema.FormKey,
            Title = schema.Title,
            Description = schema.Description,
            Eyebrow = schema.Eyebrow,
            SubmitLabel = schema.SubmitLabel,
            Columns = schema.Columns,
            ShowStepper = schema.ShowStepper,
            ValidateMode = schema.ValidateMode,
            Messages = schema.Messages,
            IgnoreDirtyPaths = schema.IgnoreDirtyPaths,
            Fields = Fields(schema.Fields, walk),
            Steps = schema.Steps.Select(s => Step(s, walk)).ToList(),
            Sections = schema.Sections.Select(s => Section(s, walk)).ToList(),
            OnBeforeSubmit = schema.OnBeforeSubmit is { } before ? (e, ct) => before(Owner(e), ct) : null,
            OnSubmit = schema.OnSubmit is { } submit ? (e, ct) => submit(Owner(e), ct) : null,
            OnBeforeNext = schema.OnBeforeNext is { } next ? (e, i, ct) => next(Owner(e), i, ct) : null,
            OnBeforePrevious = schema.OnBeforePrevious is { } previous ? (e, i, ct) => previous(Owner(e), i, ct) : null,
        };
        CheckKeys(definition);
        return new CompiledDynamic { Definition = definition, Nodes = nodes };
    }

    // A key names one value of the state, so two different fields with one key would read and write the same value with different rules: refuse them.
    // The columns of a list are keys of its rows, checked per list. Display items (info, divider) and containers hold no value and may repeat a key, and
    // one field object placed in two containers is one field.
    private static void CheckKeys(FormDefinition definition)
    {
        var seen = new Dictionary<string, object>(StringComparer.Ordinal);
        var all = definition.Fields.Concat(definition.Steps.SelectMany(s => s.Fields)).Concat(definition.Sections.SelectMany(s => s.Fields));
        CheckKeys(all, seen);
    }

    private static void CheckKeys(IEnumerable<FieldNode> fields, Dictionary<string, object> seen)
    {
        foreach (var field in fields)
        {
            if (field.Ignore) continue;
            if (field.Tabs is { } tabs) CheckKeys(tabs.SelectMany(t => t.Fields), seen);
            if (FormEngine.IsStateless(field.Kind)) continue;
            if (FormEngine.IsContainer(field.Kind))
            {
                CheckKeys(field.Fields ?? [], seen);
                continue;
            }
            if (seen.TryGetValue(field.Key, out var first) && !ReferenceEquals(first, field.Source))
            {
                throw new ArgumentException($"The schema has two fields with the key '{field.Key}'. Each field that holds a value needs its own key.", "schema");
            }
            seen[field.Key] = field.Source!;
            if (field.Fields is { Count: > 0 } columns) CheckKeys(columns, new Dictionary<string, object>(StringComparer.Ordinal));
        }
    }

    private static Func<FormEngine, T>? Adapt<T>(Func<DynamicFormController, T>? f) => f is null ? null : e => f(Owner(e));

    // The same for a delegate of a field, which may run on a row.
    private static Func<FormScope, T>? AdaptField<T>(Func<DynamicFieldContext, T>? f) => f is null ? null : e => f(new DynamicFieldContext(e));

    private static List<FieldNode> Fields(IReadOnlyList<DynamicFieldSchema>? fields, Walk walk) =>
        (fields ?? []).Select(f => Field(f, walk)).ToList();

    private static StepNode Step(DynamicStepSchema step, Walk walk) => new()
    {
        Source = step,
        Key = step.Key,
        Title = step.Title,
        Description = step.Description,
        Fields = Fields(step.Fields, walk),
        SkipWhen = Adapt(step.SkipWhen),
    };

    private static SectionNode Section(DynamicSectionSchema section, Walk walk)
    {
        var node = new SectionNode
        {
            Source = section,
            Key = section.Key,
            Label = section.Label,
            Description = section.Description,
            Optional = section.Optional,
            Span = section.Span,
            Condition = Adapt(section.VisibleWhen),
            Fields = Fields(section.Fields, walk),
        };
        walk.Nodes[section] = node;
        return node;
    }

    private static TabNode Tab(DynamicTabSchema tab, Walk walk)
    {
        walk.Enter(tab, tab.Key);
        var node = new TabNode
        {
            Source = tab,
            Key = tab.Key,
            Label = tab.Label,
            Fields = Fields(tab.Fields, walk),
            Condition = Adapt(tab.VisibleWhen),
        };
        walk.Leave(tab);
        return node;
    }

    private static FieldNode Field(DynamicFieldSchema f, Walk walk)
    {
        walk.Enter(f, f.Key);
        // What the value of a computed field is stored as depends on its kind.
        var shape = new FieldNode { Key = f.Key, Kind = f.Kind, Multiple = f.Multiple };
        var node = new FieldNode
        {
            Source = f,
            Key = f.Key,
            Kind = f.Kind,
            Label = f.Label,
            Description = f.Description,
            Hint = f.Hint,
            Help = f.Help,
            Placeholder = f.Placeholder,
            Autocomplete = f.Autocomplete,
            InputMode = f.InputMode,
            DefaultValue = f.DefaultValue,
            DefaultFactory = Adapt(f.DefaultFactory),
            Required = f.Required,
            RequiredWhen = AdaptField(f.RequiredWhen),
            RequiredMessage = f.RequiredMessage,
            Trigger = f.Trigger,
            DependsOn = f.DependsOn,
            DependsOnColumns = f.DependsOnColumns,
            Disabled = f.Disabled,
            DisabledWhen = AdaptField(f.DisabledWhen),
            DisabledReason = f.DisabledReason,
            Condition = AdaptField(f.VisibleWhen),
            Ignore = f.Ignore,
            OmitFromOutput = f.OmitFromOutput,
            DirtyCheck = f.DirtyCheck,
            Collapsible = f.Collapsible,
            DefaultCollapsed = f.DefaultCollapsed,
            Span = f.Span,
            Min = f.Min,
            Max = f.Max,
            Step = f.Step,
            Accept = f.Accept,
            MaxFileSize = f.MaxFileSize,
            MaxFiles = f.MaxFiles,
            MaxTotalBytes = f.MaxTotalBytes,
            CustomKey = f.CustomKey,
            MaxLength = f.MaxLength,
            Multiple = f.Multiple,
            Clearable = f.Clearable,
            Options = f.Options,
            OptionsFactory = AdaptField(f.OptionsFactory),
            OptionsLoader = f.OptionsLoader is { } load ? (e, ct) => load(new DynamicFieldContext(e), ct) : null,
            OnCreateOption = f.OnCreateOption,
            PasswordRequirements = f.PasswordRequirements,
            Validators = f.Validators?.Select(Rule).ToList(),
            AsyncValidators = f.AsyncValidators?.Select(AsyncRule).ToList(),
            TransformInput = f.TransformInput,
            TransformOutput = f.TransformOutput,
            Watch = f.OnChange is { } change ? (v, e) => change(v, new DynamicFieldContext(e)) : null,
            Compute = f.Computed is { } compute ? e => FormValueConverter.NormalizeForField(shape, compute(new DynamicFieldContext(e))) : null,
            OnClick = f.OnClick is { } click ? (e, ct) => click(Owner(e), ct) : null,
            DisplayKind = f.DisplayKind,
            DisplayText = f.DisplayText,
            DisplayTone = f.DisplayTone,
            Fields = f.Fields is null ? null : Fields(f.Fields, walk),
            Tabs = f.Tabs?.Select(t => Tab(t, walk)).ToList(),
            AddItemLabel = f.AddItemLabel,
        };
        walk.Leave(f);
        walk.Nodes[f] = node;
        return node;
    }

    private static ValidatorRule Rule(DynamicValidatorRule rule) =>
        new(rule.Key, rule.Message, (v, e) => rule.Validate(v, new DynamicFieldContext(e))) { LocalizedMessage = rule.LocalizedMessage };

    private static AsyncValidatorRule AsyncRule(DynamicAsyncValidatorRule rule) =>
        new(rule.Key, (v, e, ct) => rule.Validate(v, new DynamicFieldContext(e), ct)) { Debounce = rule.Debounce };
}
