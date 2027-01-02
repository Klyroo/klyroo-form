using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

// The checks of the whole model that wait for something, and the small options of a form next to them: the label of its button and the overlay options.
public sealed class ModelValidatorTests : BunitContext
{
    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    public ModelValidatorTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class Names
    {
        public HashSet<string> Taken { get; } = ["Ada"];
        public int Asked { get; set; }
    }

    private sealed class NameValidator(Names names) : IFormValidator<Signup>
    {
        public async ValueTask ValidateAsync(Signup model, FormModelErrors<Signup> errors, CancellationToken cancellationToken)
        {
            await Task.Delay(1, cancellationToken);
            names.Asked++;
            if (names.Taken.Contains(model.Name)) errors.Add(m => m.Name, "This name is taken.");
        }
    }

    [Fact]
    public async Task A_check_that_finds_an_error_stops_the_submission_and_puts_the_model_back()
    {
        FormField<Signup, string> name = null!;
        var saved = 0;
        var schema = FormSchema.For<Signup>(s =>
        {
            name = s.Field(m => m.Name);
            s.ValidateAsync(async (m, errors, ct) =>
            {
                await Task.Delay(1, ct);
                if (m.Name == "Ada") errors.Add(x => x.Name, "This name is taken.");
            });
            s.OnSubmit((_, _) => { saved++; return Task.CompletedTask; });
        });
        var model = new Signup { Name = "Grace" };
        var form = new FormController<Signup>(schema, model);
        form.Set(name, "Ada");

        Assert.False(await form.SubmitAsync((_, _) => Task.FromResult(true), model, Ct));
        Assert.Equal("This name is taken.", form.GetError(name));
        Assert.Equal(("Grace", 0), (model.Name, saved));

        form.Set(name, "Edith");
        Assert.True(await form.SubmitAsync((_, _) => Task.FromResult(true), model, Ct));
        Assert.Equal(("Edith", 1), (model.Name, saved));
    }

    [Fact]
    public async Task A_server_is_not_asked_about_a_model_that_is_already_wrong()
    {
        var asked = 0;
        var schema = FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.Validate((_, errors) => errors.Add("Not today."));
            s.ValidateAsync((_, _, _) => { asked++; return ValueTask.CompletedTask; });
        });
        var form = new FormController<Signup>(schema, new Signup { Name = "Ada" });

        Assert.False(await form.SubmitAsync(Ct));

        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task A_registered_validator_gets_the_services_of_the_form()
    {
        var names = new Names();
        Services.AddSingleton(names);
        Services.AddScoped<NameValidator>();
        var schema = FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.ValidateWith<NameValidator>();
        });
        var model = new Signup { Name = "Ada" };
        var saved = 0;
        var cut = Render<KlyFormEngine<Signup>>(p => p.Add(x => x.Schema, schema).Add(x => x.Model, model).Add(x => x.OnSubmit, _ => saved++));

        await cut.Find("form").SubmitAsync();
        Assert.Contains("This name is taken.", cut.Find("[data-form-field=Name]").TextContent);
        cut.Find("[data-form-field=Name] input").Input("Grace");
        await cut.Find("form").SubmitAsync();

        Assert.Equal((2, 1, "Grace"), (names.Asked, saved, model.Name));
    }

    [Fact]
    public async Task A_validator_object_works_without_services_and_a_missing_one_names_itself()
    {
        var given = FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.ValidateWith(new NameValidator(new Names()));
        });
        Assert.False(await new FormController<Signup>(given, new Signup { Name = "Ada" }).SubmitAsync(Ct));

        var asked = FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.ValidateWith<NameValidator>();
        });
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new FormController<Signup>(asked, new Signup { Name = "Ada" }).SubmitAsync(Ct));
        Assert.Contains("has no services", error.Message);
        var form = new FormController<Signup>(asked, new Signup { Name = "Ada" }) { Services = new ServiceCollection().BuildServiceProvider() };
        error = await Assert.ThrowsAsync<InvalidOperationException>(() => form.SubmitAsync(Ct));
        Assert.Contains("NameValidator, which is not registered", error.Message);
    }

    [Fact]
    public async Task A_cancelled_check_puts_the_model_back()
    {
        FormField<Signup, string> name = null!;
        var schema = FormSchema.For<Signup>(s =>
        {
            name = s.Field(m => m.Name);
            s.ValidateAsync(async (_, _, ct) => await Task.Delay(Timeout.Infinite, ct));
        });
        var model = new Signup { Name = "Ada" };
        var form = new FormController<Signup>(schema, model);
        form.Set(name, "Grace");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var submitted = form.SubmitAsync((_, _) => Task.FromResult(true), model, source.Token);
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => submitted);
        Assert.Equal("Ada", model.Name);
        Assert.False(form.IsSubmitting);
    }

    [Fact]
    public async Task A_check_names_a_cell_by_its_path_and_its_error_follows_the_row()
    {
        FormListField<Quote, QuoteLine> lines = null!;
        FormField<QuoteLine, string> product = null!;
        var unknown = new HashSet<string> { "b" };
        var schema = FormSchema.For<Quote>(s =>
        {
            lines = s.List(m => m.Lines, row => product = row.Field(l => l.Product));
            s.ValidateAsync((m, errors, _) =>
            {
                for (var i = 0; i < m.Lines.Count; i++)
                {
                    if (unknown.Contains(m.Lines[i].Product)) errors.Add($"Lines[{i}].Product", "We do not sell this.");
                }
                if (unknown.Count > 0) errors.Add("Lines[7].Product", "No such row.");
                return ValueTask.CompletedTask;
            });
        });
        var form = new FormController<Quote>(schema, new Quote { Lines = [new() { Product = "a" }, new() { Product = "b" }] });

        Assert.False(await form.SubmitAsync(Ct));
        Assert.Equal([null, "We do not sell this."], form.Rows(lines).Select(r => r.GetError(product)));
        Assert.Equal(["No such row."], form.FormErrors);

        form.MoveRow(lines, 1, 0);
        Assert.Equal(["We do not sell this.", null], form.Rows(lines).Select(r => r.GetError(product)));

        unknown.Clear();
        Assert.True(await form.SubmitAsync(Ct));
        Assert.Empty(form.Errors);
    }

    [Fact]
    public void A_server_error_goes_on_a_cell_until_the_user_changes_it()
    {
        FormListField<Quote, QuoteLine> lines = null!;
        FormField<QuoteLine, string> product = null!;
        var schema = FormSchema.For<Quote>(s => lines = s.List(m => m.Lines, row => product = row.Field(l => l.Product)));
        var form = new FormController<Quote>(schema, new Quote { Lines = [new() { Product = "a" }, new() { Product = "b" }] });
        var row = form.Rows(lines)[1];

        row.SetError(product, "Out of stock.", blocking: true);
        form.RemoveRow(lines, 0);
        Assert.Equal("Out of stock.", form.Rows(lines)[0].GetError(product));
        Assert.False(form.Validate());

        row.Set(product, "c");
        Assert.Null(row.GetError(product));
        Assert.True(form.Validate());

        form.RemoveRow(lines, 0);
        row.SetError(product, "Gone.");
        Assert.Empty(form.Errors);
    }

    [Fact]
    public void The_schema_names_the_submit_button_and_a_component_has_the_last_word()
    {
        var schema = FormSchema.For<Signup>(s =>
        {
            s.SubmitLabel = "Create account";
            s.Field(m => m.Name);
        });

        var own = Render<KlyFormEngine<Signup>>(p => p.Add(x => x.Schema, schema));
        var named = Render<KlyFormEngine<Signup>>(p => p.Add(x => x.Schema, schema).Add(x => x.SubmitLabel, "Join"));

        Assert.Equal("Create account", own.Find("button[type=submit]").TextContent.Trim());
        Assert.Equal("Join", named.Find("button[type=submit]").TextContent.Trim());
    }

    [Fact]
    public async Task The_overlay_options_give_the_model_the_label_and_the_save_step()
    {
        var schema = FormSchema.For<Signup>(s => s.Field(m => m.Name));
        var provider = Render<KlyFormProvider>();
        var saved = new List<string>();
        var task = Services.GetRequiredService<FormService>().CreateFormAsync(schema, new FormOverlayOptions<Signup>
        {
            Model = new Signup { Name = "Ada" },
            Mode = FormShellMode.Drawer,
            SubmitLabel = "Save",
            OnSave = (m, _, _) => { saved.Add(m.Name); return Task.FromResult(true); },
        });
        provider.Render();

        Assert.Equal("Save", provider.Find("[data-slot=form-engine] button[type=submit]").TextContent.Trim());
        await provider.Find("[data-slot=form-engine]").SubmitAsync();

        Assert.True((await task).IsCompleted);
        Assert.Equal(["Ada"], saved);
    }
}
