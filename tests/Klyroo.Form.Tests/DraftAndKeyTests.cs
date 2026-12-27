using Xunit;
using Klyroo.Form.Dynamic;

namespace Klyroo.Form.Tests;

// A restored draft replaces what the user typed, so a check of the old value must stop; and a runtime schema names each value once.
public sealed class DraftAndKeyTests
{
    [Fact]
    public async Task Restoring_a_draft_stops_the_async_checks_of_the_values_it_replaces()
    {
        var tokens = new List<CancellationToken>();
        var release = new TaskCompletionSource<string?>();
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "draft",
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "username",
                    AsyncValidators =
                    [
                        new DynamicAsyncValidatorRule("free", async (_, _, ct) =>
                        {
                            tokens.Add(ct);
                            return await release.Task.WaitAsync(ct);
                        }) { Debounce = TimeSpan.Zero },
                    ],
                },
            ],
        });
        var draft = form.ExportState();
        form.SetValue("username", "ada", markTouched: true);
        Assert.True(form.IsValidating("username"));

        form.RestoreDraft(draft);

        Assert.False(form.IsValidating("username"));
        Assert.False(form.HasPendingValidation);
        Assert.True(Assert.Single(tokens).IsCancellationRequested);
        release.SetResult("Taken");
        await Task.Yield();
        Assert.Null(form.GetError("username"));
    }

    [Fact]
    public void Two_fields_with_one_key_are_refused_with_the_key()
    {
        var schema = new DynamicFormSchema
        {
            FormKey = "dup",
            Fields =
            [
                new DynamicFieldSchema { Key = "email", Label = "Email" },
                new DynamicFieldSchema { Key = "box", Kind = FormFieldKind.Card, Fields = [new DynamicFieldSchema { Key = "email", Label = "Work email" }] },
            ],
        };

        var error = Assert.Throws<ArgumentException>(() => new DynamicFormController(schema));
        Assert.Contains("'email'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_steps_cannot_hold_fields_with_one_key()
    {
        var schema = new DynamicFormSchema
        {
            FormKey = "dup-steps",
            Steps =
            [
                new DynamicStepSchema { Key = "one", Title = "One", Fields = [new DynamicFieldSchema { Key = "name" }] },
                new DynamicStepSchema { Key = "two", Title = "Two", Fields = [new DynamicFieldSchema { Key = "name" }] },
            ],
        };

        var error = Assert.Throws<ArgumentException>(() => new DynamicFormController(schema));
        Assert.Contains("'name'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_columns_of_one_list_cannot_share_a_key()
    {
        var schema = new DynamicFormSchema
        {
            FormKey = "dup-columns",
            Fields =
            [
                new DynamicFieldSchema
                {
                    Key = "lines",
                    Kind = FormFieldKind.ArrayTable,
                    Fields = [new DynamicFieldSchema { Key = "sku" }, new DynamicFieldSchema { Key = "sku", Kind = FormFieldKind.Number }],
                },
            ],
        };

        var error = Assert.Throws<ArgumentException>(() => new DynamicFormController(schema));
        Assert.Contains("'sku'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_column_may_share_its_key_with_a_field_of_the_form_and_display_items_may_repeat_a_key()
    {
        var shared = new DynamicFieldSchema { Key = "note", Label = "Note" };
        var form = new DynamicFormController(new DynamicFormSchema
        {
            FormKey = "ok",
            Fields =
            [
                new DynamicFieldSchema { Key = "sku" },
                new DynamicFieldSchema { Key = "lines", Kind = FormFieldKind.ArrayList, Fields = [new DynamicFieldSchema { Key = "sku" }] },
                new DynamicFieldSchema { Key = "rule", Kind = FormFieldKind.Divider },
                new DynamicFieldSchema { Key = "rule", Kind = FormFieldKind.Divider },
                new DynamicFieldSchema { Key = "a", Kind = FormFieldKind.Card, Fields = [shared] },
                new DynamicFieldSchema { Key = "b", Kind = FormFieldKind.Card, Fields = [shared] },
            ],
        });

        Assert.NotNull(form);
    }
}
