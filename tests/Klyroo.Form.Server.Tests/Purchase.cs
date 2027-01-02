namespace Klyroo.Form.Server.Tests;

// The model of the static post and edit context tests: a nested member, numbers, a date, a checkbox, a choice, a multiple choice and a list whose items
// have a member the form does not edit (Note).
public sealed class Purchase
{
    public string Customer { get; set; } = "";

    public PurchaseAddress Address { get; set; } = new();

    public int Quantity { get; set; } = 1;

    public decimal Price { get; set; }

    public DateOnly? Delivery { get; set; }

    public bool Express { get; set; }

    public string? Color { get; set; }

    public List<string> Tags { get; set; } = [];

    public List<PurchaseLine> Lines { get; set; } = [];
}

public sealed class PurchaseAddress
{
    public string City { get; set; } = "";
}

public sealed class PurchaseLine
{
    public string Sku { get; set; } = "";

    public int Qty { get; set; } = 1;

    public string Note { get; set; } = "";
}

public static class PurchaseForm
{
    public static FormSchema<Purchase> Create() => FormSchema.For<Purchase>(s =>
    {
        s.Field(m => m.Customer, f => f.Required());
        s.Field(m => m.Address.City, f => f.Required());
        s.Field(m => m.Quantity, f => f.Range(1, 100));
        s.Field(m => m.Price);
        s.Field(m => m.Delivery);
        s.Field(m => m.Express);
        s.Field(m => m.Color, f => f.Options([new FormOption<string?>("red", "Red"), new FormOption<string?>("blue", "Blue")]));
        s.MultiSelect(m => m.Tags, [new FormOption<string>("a", "A"), new FormOption<string>("b", "B")]);
        s.List(m => m.Lines, row =>
        {
            row.Field(l => l.Sku, f => f.Required());
            row.Field(l => l.Qty);
        });
    });

    public static Purchase Sample() => new()
    {
        Customer = "Ada",
        Address = new PurchaseAddress { City = "Paris" },
        Quantity = 2,
        Price = 9.5m,
        Lines =
        [
            new PurchaseLine { Sku = "A1", Qty = 1, Note = "first" },
            new PurchaseLine { Sku = "B2", Qty = 2, Note = "second" },
        ],
    };
}

public sealed class Upload
{
    public string Title { get; set; } = "";

    public FormFileValue? Document { get; set; }
}

// What the pages of the test app saved, for the tests to read.
public sealed class Store
{
    public List<Purchase> Saved { get; } = [];

    public List<(string Form, IReadOnlyDictionary<string, object?> Values)> Posted { get; } = [];

    public List<(string Name, string Content)> Files { get; } = [];

    public List<App.TripPage.Trip> Trips { get; } = [];
}
