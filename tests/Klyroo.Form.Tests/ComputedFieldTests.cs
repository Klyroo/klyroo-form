using System.Text.Json;
using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Invoice
{
    public string First { get; set; } = "Ada";
    public string Last { get; set; } = "Lovelace";
    public string FullName { get; set; } = "";
    public decimal Shipping { get; set; } = 5m;
    public decimal Subtotal { get; set; }
    public decimal Total { get; set; }
    public bool Large { get; set; }
    public List<InvoiceLine> Lines { get; set; } = [];
}

public sealed class InvoiceLine
{
    public int Quantity { get; set; } = 1;
    public decimal Price { get; set; }
    public decimal Amount { get; set; }
}

// A computed field gets its value from the others after every change, before the rules, the hooks or a component see anything.
public sealed class ComputedFieldTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public ComputedFieldTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class Handles
    {
        public FormField<Invoice, string> First = null!;
        public FormField<Invoice, string> Last = null!;
        public FormField<Invoice, string> FullName = null!;
        public FormField<Invoice, decimal> Shipping = null!;
        public FormField<Invoice, decimal> Subtotal = null!;
        public FormField<Invoice, decimal> Total = null!;
        public FormField<Invoice, bool> Large = null!;
        public FormListField<Invoice, InvoiceLine> Lines = null!;
        public FormField<InvoiceLine, int> Quantity = null!;
        public FormField<InvoiceLine, decimal> Price = null!;
        public FormField<InvoiceLine, decimal> Amount = null!;
    }

    // The total is declared before what it reads: the order of the fields must not matter.
    private static (FormSchema<Invoice> Schema, Handles H) Declare(Action<FormFieldBuilder<Invoice, decimal>>? total = null, Action<FormFieldBuilder<Invoice, decimal>>? shipping = null)
    {
        var h = new Handles();
        var schema = FormSchema.For<Invoice>(s =>
        {
            h.Total = s.Field(m => m.Total, f =>
            {
                f.Computed(c => c.Get(h.Subtotal) + c.Get(h.Shipping));
                total?.Invoke(f);
            });
            h.Subtotal = s.Field(m => m.Subtotal, f => f.Computed(c => c.Rows(h.Lines).Sum(r => r.Get(h.Amount))));
            h.Large = s.Field(m => m.Large, f => f.Computed(c => c.Get(h.Total) > 100m));
            h.First = s.Field(m => m.First);
            h.Last = s.Field(m => m.Last);
            h.FullName = s.Field(m => m.FullName, f => f.Computed(c => $"{c.Get(h.First)} {c.Get(h.Last)}"));
            h.Shipping = s.Field(m => m.Shipping, f => shipping?.Invoke(f));
            h.Lines = s.List(m => m.Lines, row =>
            {
                h.Amount = row.Field(l => l.Amount, f => f.Computed((r, _) => r.Get(h.Quantity) * r.Get(h.Price)));
                h.Quantity = row.Field(l => l.Quantity);
                h.Price = row.Field(l => l.Price);
            });
        });
        return (schema, h);
    }

    private static Invoice Two() => new() { Lines = [new() { Quantity = 2, Price = 10m }, new() { Quantity = 1, Price = 4.5m }] };

    [Fact]
    public void The_values_are_there_from_the_start_and_do_not_make_the_form_dirty()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());

        Assert.Equal("Ada Lovelace", form.Get(h.FullName));
        Assert.Equal([20m, 4.5m], form.Rows(h.Lines).Select(r => r.Get(h.Amount)));
        Assert.Equal((24.5m, 29.5m, false), (form.Get(h.Subtotal), form.Get(h.Total), form.Get(h.Large)));
        Assert.False(form.IsDirty);
        Assert.True(form.IsDisabled(h.Total));
    }

    [Fact]
    public void A_change_goes_through_a_chain_of_computed_fields_whatever_their_order()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());

        form.Rows(h.Lines)[1].Set(h.Quantity, 20);

        Assert.Equal(90m, form.Rows(h.Lines)[1].Get(h.Amount));
        Assert.Equal((110m, 115m, true), (form.Get(h.Subtotal), form.Get(h.Total), form.Get(h.Large)));
        Assert.True(form.IsDirty);
        form.Rows(h.Lines)[1].Set(h.Quantity, 1);
        Assert.False(form.IsDirty);
    }

    [Fact]
    public void Rows_added_removed_and_a_reset_are_counted()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());

        form.AddRow(h.Lines, new InvoiceLine { Quantity = 3, Price = 1m });
        Assert.Equal(3m, form.Rows(h.Lines)[2].Get(h.Amount));
        Assert.Equal(27.5m, form.Get(h.Subtotal));

        form.RemoveRow(h.Lines, 0);
        Assert.Equal(7.5m, form.Get(h.Subtotal));

        form.Reset();
        Assert.Equal(24.5m, form.Get(h.Subtotal));

        form.Reset(new Invoice { Lines = [new() { Price = 7m }] });
        Assert.Equal((7m, 12m), (form.Get(h.Subtotal), form.Get(h.Total)));
        Assert.False(form.IsDirty);
    }

    [Fact]
    public void What_writes_to_a_computed_field_is_ignored()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());

        form.Set(h.Total, 1m);
        form.Rows(h.Lines)[0].Set(h.Amount, 1m);

        Assert.Equal(29.5m, form.Get(h.Total));
        Assert.Equal(20m, form.Rows(h.Lines)[0].Get(h.Amount));
        Assert.False(form.IsDirty);
    }

    [Fact]
    public void An_agent_is_told_why_it_cannot_write_one()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());
        var total = form.Fields.Single(f => f.Key == "Total");

        var written = total.TrySet(JsonSerializer.SerializeToElement(1));
        var cleared = total.Clear();

        Assert.False(written.Ok);
        Assert.Contains("computed from other fields", written.Error);
        Assert.False(cleared.Ok);
        Assert.Equal(29.5m, form.Get(h.Total));
    }

    [Fact]
    public void A_post_cannot_set_one_and_its_value_follows_what_was_posted()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());

        PostKit.Bind(form.Engine, new FormPostData { Values = new Dictionary<string, string[]> { ["Total"] = ["1"], ["Shipping"] = ["10"] } }, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(34.5m, form.Get(h.Total));
    }

    [Fact]
    public async Task Its_rules_run_on_the_new_value_and_its_value_is_written_to_the_model()
    {
        var (schema, h) = Declare(total: f => f.Rule(v => v <= 30m, "Too much."));
        var model = Two();
        var form = new FormController<Invoice>(schema, model);
        form.Set(h.Shipping, 50m);

        Assert.False(await form.SubmitAsync((_, _) => Task.FromResult(true), model, Ct));
        Assert.Equal("Too much.", form.GetError(h.Total));
        Assert.Equal(0m, model.Total);

        // The field was shown to be wrong: the change that repairs it takes the error away at once.
        form.Set(h.Shipping, 1m);
        Assert.Null(form.GetError(h.Total));
        Assert.True(await form.SubmitAsync((_, _) => Task.FromResult(true), model, Ct));
        Assert.Equal((25.5m, 20m, "Ada Lovelace"), (model.Total, model.Lines[0].Amount, model.FullName));
        Assert.False(form.IsDirty);
    }

    [Fact]
    public void A_change_hook_sees_the_computed_values_of_its_change()
    {
        var seen = new List<decimal>();
        Handles h = null!;
        (var schema, h) = Declare(shipping: f => f.OnChange((_, c) => seen.Add(c.Get(h.Total))));
        var form = new FormController<Invoice>(schema, Two());

        form.Set(h.Shipping, 6m);
        form.Set(h.Shipping, 7m);

        Assert.Equal([30.5m, 31.5m], seen);
    }

    [Fact]
    public void A_computed_field_that_reads_itself_says_so()
    {
        FormField<Invoice, decimal> a = null!, b = null!;
        var schema = FormSchema.For<Invoice>(s =>
        {
            a = s.Field(m => m.Subtotal, f => f.Computed(c => c.Get(b) + 1));
            b = s.Field(m => m.Total, f => f.Computed(c => c.Get(a) + 1));
        });

        var error = Assert.Throws<InvalidOperationException>(() => new FormController<Invoice>(schema, new Invoice()));

        Assert.Contains("'Subtotal', 'Total' never settle", error.Message);
    }

    [Fact]
    public void A_runtime_form_computes_in_the_shape_of_the_kind()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            Fields =
            [
                new DynamicFieldSchema { Key = "sum", Kind = FormFieldKind.Number, Computed = f => f.GetValue<decimal>("a") + 1 },
                new DynamicFieldSchema { Key = "a", Kind = FormFieldKind.Number, DefaultValue = 2 },
            ],
        });
        Assert.Equal(3m, form.GetValue<decimal>("sum"));

        form.SetValue("a", 4m);
        form.SetValue("sum", 100m);

        Assert.Equal(5m, form.GetValue<decimal>("sum"));
    }

    [Fact]
    public void A_draft_restores_what_was_typed_and_computes_the_rest()
    {
        var (schema, h) = Declare();
        var form = new FormController<Invoice>(schema, Two());
        form.Set(h.Shipping, 9m);
        var draft = form.ExportDraft();

        var other = new FormController<Invoice>(schema, Two());
        other.RestoreDraft(draft);

        Assert.Equal(33.5m, other.Get(h.Total));
        Assert.True(other.IsDirty);
    }

    [Fact]
    public void An_input_is_read_only_and_follows_while_the_user_types_and_a_switch_is_disabled()
    {
        var (schema, _) = Declare();
        var cut = Render<KlyFormEngine<Invoice>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, Two()));

        var total = cut.Find("[data-form-field=Total] input");
        Assert.True(total.HasAttribute("readonly"));
        Assert.False(total.HasAttribute("disabled"));
        Assert.Equal("29.5", total.GetAttribute("value"));
        Assert.True(cut.Find("[data-form-field=Large] [data-slot=form-control]").HasAttribute("disabled"));
        Assert.True(cut.Find("[data-slot=form-array-cell][data-column=Amount] input, [data-form-cell=Amount] input, [data-slot=form-array-cell] input[readonly]").HasAttribute("readonly"));

        cut.Find("[data-form-field=Shipping] input").Input("10");

        Assert.Equal("34.5", cut.Find("[data-form-field=Total] input").GetAttribute("value"));
    }
}
