using Xunit;

namespace Klyroo.Form.Tests;

// The examples of docs/guides.md ("Make a cell depend on its row" and the shared setting), as written there.
public sealed class Cart
{
    public string Country { get; set; } = "FR";
    public List<CartLine> Lines { get; set; } = [];
}

public sealed class CartLine
{
    public string Product { get; set; } = "";
    public string? Size { get; set; }
    public int Quantity { get; set; } = 1;
    public int Available { get; set; } = 10;
}

public interface IStock
{
    Task<bool> HasAsync(string product, string country, CancellationToken cancellationToken);
}

public static class CartForm
{
    public static FormSchema<Cart> Create(IStock stock) => FormSchema.For<Cart>(s =>
    {
        var country = s.Field(b => b.Country);
        s.List(b => b.Lines, row =>
        {
            var product = row.Field(l => l.Product, f => f
                .Required()
                .RuleAsync(async (value, line, form, ct) =>
                    await stock.HasAsync(value, form.Get(country) ?? "", ct) ? null : "Out of stock"));
            row.Field(l => l.Size, f => f
                .VisibleWhen((line, form) => line.Get(product) is "shirt" or "shoes")
                .Required((line, form) => line.Get(product) == "shirt")
                .Options((line, form) => line.Get(product) == "shirt"
                    ? [new("S", "Small"), new("M", "Medium"), new("L", "Large")]
                    : [new("40", "40"), new("41", "41"), new("42", "42")]));
            var available = row.Field(l => l.Available, f => f.Disabled());
            row.Field(l => l.Quantity, f => f
                .DependsOnColumns(available)
                .DisabledWhen((line, form) => line.Get(available) == 0, "Out of stock")
                .Rule((value, line, form) => value <= line.Get(available), "More than we have"));
        });
    });
}

public static class SharedSettings
{
    public static TBuilder Reference<TModel, TBuilder>(this FormFieldBuilderBase<TModel, string, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, string, TBuilder> =>
        field.MaxLength(12).Placeholder("REF-0000").Rule(value => value.Length == 0 || value.StartsWith("REF-", StringComparison.Ordinal), "Start with REF-");
}

public sealed class RowGuideTests
{
    private sealed class Stock : IStock
    {
        public Task<bool> HasAsync(string product, string country, CancellationToken cancellationToken) => Task.FromResult(product != "vase");
    }

    [Fact]
    public async Task The_guide_example_checks_each_line_on_its_own()
    {
        var schema = CartForm.Create(new Stock());
        var form = new FormController<Cart>(schema, new Cart
        {
            Lines = [new() { Product = "shirt" }, new() { Product = "vase" }, new() { Product = "mug", Quantity = 11 }, new() { Product = "shoes", Size = "40" }],
        });
        Assert.False(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.Equal(["Lines[0].Size", "Lines[1].Product", "Lines[2].Quantity"], form.GetErrorEntries().Select(e => e.Path));
    }

    [Fact]
    public void The_shared_setting_works_on_a_field_and_on_a_column()
    {
        var schema = FormSchema.For<Cart>(s =>
        {
            s.Field(b => b.Country, f => f.Reference());
            s.List(b => b.Lines, row => row.Field(l => l.Product, f => f.Reference().Required((_, _) => true)));
        });
        var form = new FormController<Cart>(schema, new Cart { Lines = [new() { Product = "REF-1" }, new() { Product = "1" }] });
        Assert.False(form.Validate());
        Assert.Equal(["Country", "Lines[1].Product"], form.Errors.Keys);
    }
}
