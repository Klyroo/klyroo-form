using System.Text;
using System.Text.Json;
using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// The state of a field and the rows of a repeatable list, seen by code that does not know the model: IFormFieldAccess and IFormListFieldAccess.
public sealed class RuntimeListTests
{
    private sealed class Line
    {
        public string Sku { get; set; } = "";

        public int Quantity { get; set; } = 1;

        public bool Gift { get; set; }

        public string? Note { get; set; }

        public string? Code { get; set; }
    }

    private sealed class Order
    {
        public string Customer { get; set; } = "";

        public List<Line> Lines { get; set; } = [];
    }

    private static FormController<Order> Typed(params Line[] lines) => new(
        FormSchema.For<Order>(s =>
        {
            s.Field(o => o.Customer, f => f.Required());
            s.List(o => o.Lines, row =>
            {
                row.Field(l => l.Sku, f => f.Required().Trigger(FormValidationTrigger.Input));
                row.Field(l => l.Quantity, f => f.Range(1, 5).Default(1));
                var gift = row.Field(l => l.Gift);
                row.Field(l => l.Note, f => f.VisibleWhen((r, _) => r.Get(gift)));
                row.Field(l => l.Code, f => f.AsPassword());
            });
        }),
        new Order { Customer = "Ada", Lines = [.. lines] });

    private static IFormListFieldAccess List(IFormRuntime form) => Assert.IsAssignableFrom<IFormListFieldAccess>(form.Fields.Single(f => f.Key is "Lines" or "lines"));

    private static IFormFieldAccess Cell(IFormListFieldAccess list, int row, string key) => list.GetCells(row).Single(c => c.Key == key);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    private static string Text(IFormFieldAccess field)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) field.WriteValue(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    [Fact]
    public void A_field_tells_its_error_and_whether_it_is_dirty()
    {
        IFormRuntime form = Typed();
        var customer = form.Fields.Single(f => f.Key == "Customer");
        Assert.IsNotAssignableFrom<IFormListFieldAccess>(customer);
        Assert.False(customer.IsDirty);
        Assert.Null(customer.Error);

        Assert.True(customer.Clear().Ok);

        Assert.True(customer.IsDirty);
        Assert.Equal(FormMessages.Default.Required, customer.Error);

        customer.Reset();
        Assert.False(customer.IsDirty);
        Assert.Null(customer.Error);
    }

    [Fact]
    public async Task A_field_tells_that_a_rule_checks_its_value()
    {
        var gate = new TaskCompletionSource<string?>();
        IFormRuntime form = new FormController<Order>(
            FormSchema.For<Order>(s => s.Field(o => o.Customer, f => f.RuleAsync(async (_, _, ct) => await gate.Task.WaitAsync(ct), TimeSpan.Zero))),
            new Order());
        var customer = form.Fields.Single();

        customer.TrySet(Json("\"Ada\""));
        Assert.True(customer.IsValidating);

        gate.SetResult("Unknown customer");
        Assert.False(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.False(customer.IsValidating);
        Assert.Equal("Unknown customer", customer.Error);
    }

    [Fact]
    public void Rows_are_added_moved_and_removed_and_a_wrong_position_is_refused_with_a_reason()
    {
        var form = Typed(new Line { Sku = "A" }, new Line { Sku = "B" });
        var list = List(form);
        Assert.Equal(2, list.RowCount);

        Assert.True(list.AddRow().Ok);
        Assert.Equal(3, list.RowCount);
        Assert.Equal("1", Text(Cell(list, 2, "Quantity")));
        Assert.True(Cell(list, 2, "Sku").TrySet(Json("\"C\"")).Ok);

        Assert.True(list.MoveRow(2, 0).Ok);
        Assert.True(list.RemoveRow(1).Ok);

        Assert.Equal(["C", "B"], form.CreateModel().Lines.Select(l => l.Sku));
        Assert.True(list.IsDirty);
        Assert.Contains("no row 2", list.RemoveRow(2).Error);
        Assert.False(list.MoveRow(0, 2).Ok);
        Assert.False(list.RemoveRow(-1).Ok);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.GetCells(2));
        Assert.Contains("repeatable list", list.Clear().Error);
        Assert.False(list.TrySet(Json("[]")).Ok);
    }

    [Fact]
    public void A_cell_is_read_and_written_under_the_rules_of_its_column_and_its_row()
    {
        var form = Typed(new Line { Sku = "A" }, new Line { Sku = "B", Gift = true });
        var list = List(form);

        Assert.True(Cell(list, 0, "Note").IsHidden);
        Assert.False(Cell(list, 1, "Note").IsHidden);
        Assert.True(Cell(list, 0, "Sku").IsRequired);
        Assert.False(Cell(list, 0, "Quantity").IsDirty);

        var tooMany = Cell(list, 0, "Quantity").TrySet(Json("9"));
        Assert.False(tooMany.Ok);
        Assert.Contains("at most 5", tooMany.Error);
        Assert.True(Cell(list, 0, "Quantity").TrySet(Json("3")).Ok);
        Assert.True(Cell(list, 0, "Quantity").IsDirty);
        Assert.False(Cell(list, 1, "Quantity").IsDirty);

        Assert.True(Cell(list, 0, "Gift").Toggle().Ok);
        Assert.False(Cell(list, 0, "Note").IsHidden);

        var sku = Cell(list, 0, "Sku");
        Assert.True(sku.Clear().Ok);
        Assert.Equal(FormMessages.Default.Required, sku.Error);
        Assert.Null(list.Error);
    }

    [Fact]
    public void A_cell_stays_with_its_row_and_goes_back_to_the_baseline_of_that_row()
    {
        var form = Typed(new Line { Sku = "A" }, new Line { Sku = "B" });
        var list = List(form);
        var sku = Cell(list, 1, "Sku");
        sku.TrySet(Json("\"\""));
        list.MoveRow(1, 0);

        Assert.True(sku.IsDirty);
        Assert.NotNull(sku.Error);
        sku.Reset();

        Assert.False(sku.IsDirty);
        Assert.Null(sku.Error);
        Assert.Equal(["B", "A"], form.CreateModel().Lines.Select(l => l.Sku));

        list.RemoveRow(0);
        Assert.True(sku.IsHidden);
        Assert.False(sku.IsDirty);
        Assert.Contains("removed", sku.TrySet(Json("\"Z\"")).Error);
        sku.Reset();
        Assert.Equal(["A"], form.CreateModel().Lines.Select(l => l.Sku));
    }

    [Fact]
    public async Task A_cell_of_an_added_row_is_dirty_until_the_form_is_saved()
    {
        var form = Typed();
        var list = List(form);
        list.AddRow();
        var quantity = Cell(list, 0, "Quantity");
        Assert.True(quantity.IsDirty);
        quantity.TrySet(Json("4"));

        quantity.Reset();
        Assert.Equal("1", Text(quantity));

        Cell(list, 0, "Sku").TrySet(Json("\"A\""));
        Assert.True(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.False(quantity.IsDirty);
        quantity.TrySet(Json("2"));
        Assert.True(quantity.IsDirty);
        quantity.Reset();
        Assert.Equal("1", Text(quantity));
        Assert.False(form.IsDirty);
    }

    [Fact]
    public void The_rows_as_json_leave_out_a_sensitive_column()
    {
        var list = List(Typed(new Line { Sku = "A", Code = "secret" }));

        Assert.Equal("""[{"Sku":"A","Quantity":1,"Gift":false,"Note":null,"Code":null}]""", Text(list));
        Assert.True(Cell(list, 0, "Code").Sensitive);
        Assert.Equal("null", Text(Cell(list, 0, "Code")));
    }

    [Fact]
    public void A_disabled_list_disables_its_cells_and_a_dynamic_list_works_the_same_way()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            Fields =
            [
                new DynamicFieldSchema { Key = "locked", Kind = FormFieldKind.Checkbox },
                new DynamicFieldSchema
                {
                    Key = "lines",
                    Kind = FormFieldKind.ArrayTable,
                    DisabledWhen = f => f.GetValue<bool>("locked"),
                    Fields =
                    [
                        new DynamicFieldSchema { Key = "id", Kind = FormFieldKind.Hidden },
                        new DynamicFieldSchema { Key = "size", Kind = FormFieldKind.Select, Options = [new("s", "Small"), new("l", "Large")] },
                    ],
                },
            ],
        });
        var list = List(form);
        list.AddRow();
        var size = Assert.Single(list.GetCells(0));

        Assert.Equal(["s", "l"], size.Options.Select(o => o.Value));
        Assert.True(size.TrySet(Json("\"Large\"")).Ok);
        Assert.Equal("\"l\"", Text(size));
        Assert.False(size.IsDisabled);
        Assert.False(size.IsOffPage);

        form.SetValue("locked", true);
        Assert.True(list.IsDisabled);
        Assert.True(size.IsDisabled);
    }
}
