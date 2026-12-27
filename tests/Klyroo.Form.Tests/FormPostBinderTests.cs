using System.Globalization;
using Xunit;

namespace Klyroo.Form.Tests;

// What a form posted from static server rendering becomes in the engine: the text of each input read as its control reads it, in the culture of the request.
public sealed class FormPostBinderTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    private static FormController<Purchase> Controller(Purchase? model = null) => new(PurchaseForm.Create(), model ?? PurchaseForm.Sample());

    private static void Post(FormController<Purchase> controller, Dictionary<string, string[]> values, CultureInfo? culture = null,
        Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>? rows = null,
        Dictionary<string, IReadOnlyList<FormFileValue>>? files = null) =>
        FormPostBinder.Bind(controller.Engine, new FormPostData { Values = values, Rows = rows ?? [], Files = files ?? [] }, culture ?? English);

    [Fact]
    public void Posted_text_lands_in_the_fields_without_touching_them()
    {
        var c = Controller();
        Post(c, new() { ["Customer"] = [""], ["Address.City"] = ["Lyon"] });

        Assert.Equal("", c.Raw("Customer"));
        Assert.Equal("Lyon", c.Raw("Address.City"));
        // Errors wait for the action that validates (a submit, Next).
        Assert.Null(c.ErrorOf("Customer"));
        Assert.True(c.IsDirty);
    }

    [Fact]
    public void A_field_the_post_does_not_name_keeps_its_value()
    {
        var c = Controller();
        Post(c, new() { ["Customer"] = ["Grace"] });

        Assert.Equal("Paris", c.Raw("Address.City"));
        Assert.Equal(2, c.Output()["Lines"] is List<Dictionary<string, object?>> rows ? rows.Count : -1);
    }

    [Theory]
    [InlineData("en-US", "1234.5", 1234.5)]
    [InlineData("en-US", "1,234.5", 1234.5)]
    [InlineData("fr-FR", "1234,5", 1234.5)]
    [InlineData("fr-FR", "1 234,5", 1234.5)]
    [InlineData("fr-FR", "12.5", 12.5)]
    [InlineData("de-DE", "1.234,5", 1234.5)]
    public void Numbers_read_the_invariant_form_then_the_culture_of_the_request(string culture, string text, double expected)
    {
        var c = Controller();
        Post(c, new() { ["Price"] = [text] }, CultureInfo.GetCultureInfo(culture));

        Assert.Equal(expected, Convert.ToDouble(c.Raw("Price"), CultureInfo.InvariantCulture));
        Assert.Null(c.ErrorOf("Price"));
    }

    [Theory]
    [InlineData("en-US", "1,5")]
    [InlineData("en-US", "12,34,5")]
    [InlineData("fr-FR", "abc")]
    public void Text_that_is_no_number_keeps_the_form_from_submitting(string culture, string text)
    {
        var c = Controller();
        Post(c, new() { ["Price"] = [text] }, CultureInfo.GetCultureInfo(culture));

        // The text stays, so the input shows it again, and the error says what is wrong; 1,5 in English is never 15.
        Assert.Equal(text, c.Raw("Price"));
        Assert.Equal(c.Engine.Messages.InvalidValue, c.ErrorOf("Price"));
        Assert.True(c.HasBlockingErrors);
    }

    [Theory]
    [InlineData("en-US", "2026-12-31", "2026-12-31")]
    [InlineData("fr-FR", "31/12/2026", "2026-12-31")]
    [InlineData("en-US", "12/31/2026", "2026-12-31")]
    public void Dates_read_iso_then_the_culture_of_the_request(string culture, string text, string expected)
    {
        var c = Controller();
        Post(c, new() { ["Delivery"] = [text] }, CultureInfo.GetCultureInfo(culture));

        Assert.Equal(expected, c.Raw("Delivery"));
    }

    [Fact]
    public void A_date_that_is_no_date_is_an_error()
    {
        var c = Controller();
        Post(c, new() { ["Delivery"] = ["32/13/2026"] }, French);

        Assert.Equal(c.Engine.Messages.InvalidValue, c.ErrorOf("Delivery"));
    }

    [Fact]
    public void A_checkbox_is_on_only_when_true_was_posted()
    {
        var c = Controller();
        Post(c, new() { ["Express"] = ["false", "true"] });
        Assert.Equal(true, c.Raw("Express"));

        Post(c, new() { ["Express"] = ["false"] });
        Assert.Equal(false, c.Raw("Express"));
    }

    [Fact]
    public void A_choice_takes_only_one_of_its_options()
    {
        var c = Controller();
        Post(c, new() { ["Color"] = ["blue"] });
        Assert.Equal("blue", c.Raw("Color"));

        Post(c, new() { ["Color"] = ["green"] });
        Assert.Equal("blue", c.Raw("Color"));
        Assert.Equal(c.Engine.Messages.InvalidValue, c.ErrorOf("Color"));

        Post(c, new() { ["Color"] = [""] });
        Assert.Null(c.Raw("Color"));
    }

    [Fact]
    public void A_multiple_choice_reads_every_checked_option_after_its_marker()
    {
        var c = Controller();
        Post(c, new() { ["Tags"] = ["", "a", "b"] });
        Assert.Equal(["a", "b"], Assert.IsAssignableFrom<IEnumerable<string>>(c.Raw("Tags")));

        // Only the marker: every box unchecked.
        Post(c, new() { ["Tags"] = [""] });
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(c.Raw("Tags")));

        Post(c, new() { ["Tags"] = ["", "z"] });
        Assert.Equal(c.Engine.Messages.InvalidValue, c.ErrorOf("Tags"));
    }

    [Fact]
    public void Rows_are_rebuilt_on_the_items_they_were_loaded_from()
    {
        var model = PurchaseForm.Sample();
        var second = model.Lines[1];
        var c = Controller(model);
        var rows = new Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>
        {
            // The first loaded row was removed on the page: the second comes first, then a row added since.
            ["Lines"] = new()
            {
                [0] = new() { ["$row"] = ["1"], ["Sku"] = ["B3"], ["Qty"] = ["4"] },
                [1] = new() { ["$row"] = [""], ["Sku"] = ["C1"], ["Qty"] = ["1"] },
            },
        };
        Post(c, new() { ["Lines"] = [""] }, rows: rows);
        c.ApplyTo(model);

        Assert.Equal(2, model.Lines.Count);
        Assert.Same(second, model.Lines[0]);
        Assert.Equal(("B3", 4, "second"), (model.Lines[0].Sku, model.Lines[0].Qty, model.Lines[0].Note));
        Assert.Equal(("C1", ""), (model.Lines[1].Sku, model.Lines[1].Note));
    }

    [Fact]
    public void A_list_named_without_rows_is_emptied()
    {
        var c = Controller();
        Post(c, new() { ["Lines"] = [""] });

        Assert.Empty(c.Engine.GetArrayItems("Lines"));
    }

    [Fact]
    public void A_cell_that_is_no_value_shows_its_error_until_it_changes()
    {
        var c = Controller();
        var rows = new Dictionary<string, Dictionary<int, Dictionary<string, string[]>>>
        {
            ["Lines"] = new() { [0] = new() { ["$row"] = ["0"], ["Sku"] = ["A1"], ["Qty"] = ["many"] } },
        };
        Post(c, new() { ["Lines"] = [""] }, rows: rows);

        Assert.Equal(c.Engine.Messages.InvalidValue, c.Engine.GetArrayItemError("Lines", 0, "Qty"));
        Assert.True(c.HasBlockingErrors);

        c.Engine.SetArrayItemValue("Lines", 0, "Qty", 3d);
        Assert.Null(c.Engine.GetArrayItemError("Lines", 0, "Qty"));
        Assert.False(c.HasBlockingErrors);
    }

    [Fact]
    public void The_error_of_a_cell_moves_with_its_row()
    {
        var c = Controller();
        c.Engine.AddArrayItem(c.Engine.AllFields.First(f => f.Key == "Lines"));
        c.Engine.SetError(FormEngine.CellPath("Lines", 2, "Sku"), "taken", blocking: true);

        c.Engine.RemoveArrayItem("Lines", 0);

        Assert.Equal("taken", c.Engine.GetArrayItemError("Lines", 1, "Sku"));
        c.Engine.RemoveArrayItem("Lines", 1);
        Assert.False(c.HasBlockingErrors);
    }

    [Fact]
    public void Posted_files_go_to_their_field_and_no_file_leaves_it_alone()
    {
        var schema = FormSchema.For<Upload>(s => s.Field(m => m.Document));
        var c = new FormController<Upload>(schema);
        var file = FormFileValue.FromBytes("a.txt", [1, 2, 3], "text/plain");

        FormPostBinder.Bind(c.Engine, new FormPostData { Files = new Dictionary<string, IReadOnlyList<FormFileValue>> { ["Document"] = [file] } }, English);
        Assert.Same(file, c.Raw("Document"));

        FormPostBinder.Bind(c.Engine, new FormPostData { Files = new Dictionary<string, IReadOnlyList<FormFileValue>> { ["Document"] = [] } }, English);
        Assert.Same(file, c.Raw("Document"));
    }

    [Fact]
    public void A_field_disabled_for_good_is_never_written_by_a_post()
    {
        var schema = FormSchema.For<Purchase>(s =>
        {
            s.Field(m => m.Customer, f => f.Disabled());
            s.Field(m => m.Address.City);
        });
        var c = new FormController<Purchase>(schema, PurchaseForm.Sample());
        FormPostBinder.Bind(c.Engine, new FormPostData { Values = new Dictionary<string, string[]> { ["Customer"] = ["Mallory"], ["Address.City"] = ["Nice"] } }, English);

        Assert.Equal("Ada", c.Raw("Customer"));
        Assert.Equal("Nice", c.Raw("Address.City"));
    }

    [Fact]
    public void Kinds_without_an_own_control_value_read_as_their_control()
    {
        var field = new FieldNode { Key = "tags", Kind = FormFieldKind.Tag };
        Assert.Equal(FormPostBinder.ReadResult.Value, FormPostBinder.Read(field, [], ["a, b,,a"], English, out var tags));
        Assert.Equal(["a", "b"], Assert.IsAssignableFrom<IEnumerable<string>>(tags));

        var range = new FieldNode { Key = "range", Kind = FormFieldKind.DateRange };
        Assert.Equal(FormPostBinder.ReadResult.Value, FormPostBinder.Read(range, [], ["2026-01-02", "03/01/2026"], French, out var dates));
        Assert.Equal(["2026-01-02", "2026-01-03"], Assert.IsAssignableFrom<IEnumerable<string>>(dates));

        var rating = new FieldNode { Key = "stars", Kind = FormFieldKind.Rating, Max = 5 };
        Assert.Equal(FormPostBinder.ReadResult.Value, FormPostBinder.Read(rating, [], ["", "4"], English, out var stars));
        Assert.Equal(4, stars);
        Assert.Equal(FormPostBinder.ReadResult.Invalid, FormPostBinder.Read(rating, [], ["9"], English, out _));

        var time = new FieldNode { Key = "at", Kind = FormFieldKind.Time };
        Assert.Equal(FormPostBinder.ReadResult.Value, FormPostBinder.Read(time, [], ["14:30"], French, out var at));
        Assert.Equal("14:30", at);

        var auto = new FieldNode { Key = "city", Kind = FormFieldKind.AutoComplete };
        FormPostBinder.Read(auto, [new FormOptionItem("LYS", "Lyon")], ["lyon"], English, out var city);
        Assert.Equal("LYS", city);
    }

    public sealed class Upload
    {
        public FormFileValue? Document { get; set; }
    }
}
