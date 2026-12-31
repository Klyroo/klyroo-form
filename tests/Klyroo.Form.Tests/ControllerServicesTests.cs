using System.ComponentModel.DataAnnotations;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The services the checks of a model get: those of the controller, which the components set to their own.
public sealed class ControllerServicesTests : BunitContext
{
    private sealed class Tenant(string name)
    {
        public string Name { get; } = name;
    }

    private sealed class Invite : IValidatableObject
    {
        public string Team { get; set; } = "";

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var tenant = validationContext.GetService<Tenant>();
            if (tenant?.Name != Team) yield return new ValidationResult($"Not a team of {tenant?.Name ?? "nobody"}", [nameof(Team)]);
        }
    }

    // One schema for every user, as an app declares it.
    private static readonly FormSchema<Invite> Schema = FormSchema.For<Invite>(s => s.FromDataAnnotations());

    public ControllerServicesTests()
    {
        Services.AddKlyrooForm();
        Services.AddScoped(_ => new Tenant("Blue"));
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static IServiceProvider Provider(string tenant) => new ServiceCollection().AddSingleton(new Tenant(tenant)).BuildServiceProvider();

    private static async Task<string?> ErrorAsync(FormController<Invite> form)
    {
        await form.SubmitAsync(TestContext.Current.CancellationToken);
        return form.GetErrorEntries().SingleOrDefault()?.Message;
    }

    [Fact]
    public async Task Two_controllers_of_one_schema_have_their_own_services()
    {
        var red = new FormController<Invite>(Schema, new Invite { Team = "Red" }) { Services = Provider("Red") };
        var green = new FormController<Invite>(Schema, new Invite { Team = "Red" }) { Services = Provider("Green") };
        var none = new FormController<Invite>(Schema, new Invite { Team = "Red" });

        Assert.Null(await ErrorAsync(red));
        Assert.Equal("Not a team of Green", await ErrorAsync(green));
        Assert.Null(none.Services);
        Assert.Equal("Not a team of nobody", await ErrorAsync(none));
    }

    [Fact]
    public async Task The_components_give_the_form_their_own_services()
    {
        var engine = Render<KlyFormEngine<Invite>>(p => p.Add(x => x.Schema, Schema).Add(x => x.Model, new Invite { Team = "Red" }));
        Assert.Equal("Not a team of Blue", await ErrorAsync(engine.Instance.EffectiveController!));

        var page = Render<KlyFormPage<Invite>>(p => p.Add(x => x.Schema, Schema).Add(x => x.Model, new Invite { Team = "Blue" }));
        Assert.Null(await ErrorAsync(page.Instance.EffectiveController!));

        var alone = new FormController<Invite>(Schema, new Invite { Team = "Red" });
        Render<KlyFormFieldView<Invite>>(p => p.Add(x => x.Form, alone).Add(x => x.Field, Handle()));
        Assert.Equal("Not a team of Blue", await ErrorAsync(alone));

        static FormItem<Invite> Handle()
        {
            FormItem<Invite>? team = null;
            FormSchema.For<Invite>(s => team = s.Field(m => m.Team));
            return team!;
        }
    }

    [Fact]
    public async Task The_services_your_code_sets_win_over_those_of_the_component()
    {
        var form = new FormController<Invite>(Schema, new Invite { Team = "Red" }) { Services = Provider("Red") };
        Render<KlyFormEngine<Invite>>(p => p.Add(x => x.Form, form));
        Assert.Null(await ErrorAsync(form));

        form.Services = null;
        Assert.Equal("Not a team of Blue", await ErrorAsync(form));
    }
}
