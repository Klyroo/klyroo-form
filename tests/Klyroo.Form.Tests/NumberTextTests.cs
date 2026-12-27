using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Measure
{
    public double Ratio { get; set; }
}

// The text of a number is read with the invariant syntax only: a sign, digits, a point and an exponent. Text in another syntax is no number, so the
// field reports it instead of storing another number.
public sealed class NumberTextTests
{
    [Theory]
    [InlineData("1,5")]
    [InlineData("1,000")]
    [InlineData("(5)")]
    [InlineData("1 000")]
    public void Text_in_another_number_syntax_is_no_number(string text) =>
        Assert.Null(FormValueConverter.NumberFromInput(text));

    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData(" 2 ", 2.0)]
    [InlineData("-3e2", -300.0)]
    [InlineData("+4", 4.0)]
    public void Invariant_numbers_are_read(string text, double expected) =>
        Assert.Equal(expected, Assert.IsType<double>(FormValueConverter.NumberFromInput(text)));

    [Fact]
    public void A_custom_control_that_types_a_decimal_comma_keeps_the_text_and_reports_it()
    {
        var schema = FormSchema.For<Measure>(s => s.Field(m => m.Ratio));
        var controller = new FormController<Measure>(schema);
        var engine = controller.Engine;
        var node = schema.Node("Ratio");
        var binding = new ControlBinding(engine, node, "ratio", null, () => engine.GetValue("Ratio"),
            v => engine.SetValue("Ratio", v), v => engine.SetValue("Ratio", v, markTouched: true), () => engine.MarkTouched("Ratio"),
            null, false, false, false, null, null, "form-control", isCell: false);
        var context = (FormControlContext<double>)node.ContextFactory!(binding);

        context.SetText("1,5");

        Assert.Equal("1,5", controller.Raw("Ratio"));
        Assert.False(controller.Validate());
        Assert.Equal(FormMessages.Default.InvalidValue, controller.ErrorOf("Ratio"));
    }

    [Fact]
    public void A_number_bound_is_not_checked_against_text_read_with_thousands_separators()
    {
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "bounds",
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "qty", Kind = FormFieldKind.Number, Max = 10,
                    Validators = [new DynamicValidatorRule("number", "Enter a number", (v, _) => v is null or double or decimal)],
                },
            ],
        });

        form.SetValue("qty", "1,5", markTouched: true);

        Assert.Equal("Enter a number", form.GetError("qty"));
    }
}
