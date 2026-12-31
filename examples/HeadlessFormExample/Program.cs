using Klyroo.Form;

// Klyroo.Form.Core without a page: the schema and the controller that a view model, a test or a console app drives.
// Run it with: dotnet run --project examples/HeadlessFormExample
var takenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bob@klyroo.dev" };

FormField<Signup, string> email = null!;
FormField<Signup, Plan> plan = null!;
FormField<Signup, string?> company = null!;
FormListField<Signup, Teammate> team = null!;
var schema = FormSchema.For<Signup>(s =>
{
    s.FormKey = "signup";
    email = s.Field(m => m.Email, f => f
        .Required()
        .Rule(v => v.Contains('@', StringComparison.Ordinal), "Enter an email address"));
    plan = s.Field(m => m.Plan, f => f.AsRadio());

    // Shown and required for a team only: a field that is not shown is neither checked nor written.
    company = s.Field(m => m.Company, f => f.Required(c => c.Get(plan) == Plan.Team).VisibleWhen(c => c.Get(plan) == Plan.Team));
    // The rules and conditions of a column receive the row they run on, then the form.
    team = s.List(m => m.Team, row => row.Field(t => t.Name, f => f
        .Required((teammate, form) => form.Get(plan) == Plan.Team)
        .Rule((name, teammate, form) => teammate.Index == 0 || form.Get(plan) == Plan.Team, "The free plan has one teammate")), addLabel: "Add a teammate");

    // The check of your server, on submit. The error lands on the field.
    s.OnBeforeSubmit(async (signup, form) =>
    {
        await Task.Delay(10); // call your service here
        if (!takenEmails.Contains(signup.Email)) return true;
        form.SetError(email, "This email is already registered");
        return false;
    });
});

using var form = new FormController<Signup>(schema);

// 1. A value the rules refuse. The company is required because the plan is Team.
form.Set(email, "bob", markTouched: true);
form.Set(plan, Plan.Team);
await SubmitAsync("Incomplete");

// 2. The rules pass, and the server refuses the email.
form.Set(email, "bob@klyroo.dev");
form.Set(company, "Analytical Engines");
form.AddRow(team, new Teammate { Name = "Grace" });
await SubmitAsync("Taken");

// 3. A free email. The save step receives the model, and the form is no longer dirty after it.
form.Set(email, "alice@klyroo.dev");
await SubmitAsync("Valid");
Console.WriteLine($"Submitted email: {form.CreateModel().Email}");
Console.WriteLine($"Unsaved changes: {form.IsDirty}");

async Task SubmitAsync(string title)
{
    var saved = await form.SubmitAsync((signup, _) =>
    {
        Console.WriteLine($"  saving {signup.Email}, {signup.Plan} plan of {signup.Company} with {string.Join(", ", signup.Team.Select(t => t.Name))}");
        return Task.FromResult(true);
    });
    Console.WriteLine($"{title}: saved={saved}");
    foreach (var (key, message) in form.Errors.OrderBy(e => e.Key, StringComparer.Ordinal))
    {
        Console.WriteLine($"  {key}: {message}");
    }
}

public enum Plan { Free, Team }

public sealed class Signup
{
    public string Email { get; set; } = "";

    public Plan Plan { get; set; }

    public string? Company { get; set; }

    public List<Teammate> Team { get; set; } = [];
}

public sealed class Teammate
{
    public string Name { get; set; } = "";
}
