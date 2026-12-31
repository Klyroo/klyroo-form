using Klyroo.Form.Dynamic;
using Xunit;

namespace Klyroo.Form.Tests;

// An asynchronous rule that reads another field (DependsOn) checks the pair of values: its result for one value of the other field says nothing about another.
public sealed class AsyncDependencyTests
{
    private sealed class Directory
    {
        public List<(string? Name, string? Domain)> Calls { get; } = [];
        public HashSet<string> Taken { get; } = ["ada@old"];

        public DynamicAsyncValidatorRule Rule() =>
            new("free", (value, form, _) =>
            {
                var name = value?.ToString();
                var domain = form.GetValue("domain")?.ToString();
                Calls.Add((name, domain));
                return ValueTask.FromResult<string?>(Taken.Contains($"{name}@{domain}") ? "Taken" : null);
            })
            { Debounce = TimeSpan.Zero };
    }

    private static DynamicFormController Form(Directory directory) => new(new DynamicFormSchema
    {
        FormKey = "account",
        Fields =
        [
            new DynamicFieldSchema { Key = "domain", Label = "Domain" },
            new DynamicFieldSchema { Key = "username", Label = "Username", DependsOn = ["domain"], AsyncValidators = [directory.Rule()] },
        ],
    });

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_change_of_the_field_a_rule_depends_on_checks_the_value_again()
    {
        var directory = new Directory();
        var form = Form(directory);
        form.SetValue("domain", "old");
        form.SetValue("username", "ada", markTouched: true);
        await Until(() => form.GetError("username") == "Taken");

        form.SetValue("domain", "new");

        await Until(() => !form.IsValidating("username"));
        Assert.Null(form.GetError("username"));
        Assert.Equal(("ada", "new"), directory.Calls[^1]);
    }

    [Fact]
    public async Task Submit_does_not_reuse_the_result_for_another_value_of_the_field_a_rule_depends_on()
    {
        var directory = new Directory();
        var form = Form(directory);
        form.SetValue("domain", "new");
        form.SetValue("username", "ada", markTouched: true);
        await Until(() => !form.IsValidating("username"));
        Assert.Null(form.GetError("username"));

        form.SetValue("domain", "old");
        await Until(() => !form.IsValidating("username"));

        Assert.False(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Taken", form.GetError("username"));
        Assert.Contains(("ada", "old"), directory.Calls);
    }

    [Fact]
    public async Task A_result_is_reused_while_neither_the_value_nor_the_fields_it_depends_on_change()
    {
        var directory = new Directory();
        var form = Form(directory);
        form.SetValue("domain", "new");
        form.SetValue("username", "ada", markTouched: true);
        await Until(() => !form.IsValidating("username"));
        var calls = directory.Calls.Count;

        Assert.True(await form.SubmitAsync(TestContext.Current.CancellationToken));
        Assert.Equal(calls, directory.Calls.Count);
    }
}
