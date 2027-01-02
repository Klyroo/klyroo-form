# Guides

Task-oriented recipes. Each one states a goal, shows complete code and explains the parts that are not obvious. Every recipe uses the typed API: a schema declared with `FormSchema.For<TModel>`, a `FormController<TModel>` and the `KlyFormEngine<TModel>` and `KlyFormPage<TModel>` components. The Blazor samples assume the setup from [Getting started](getting-started.md): `AddKlyrooForm()` is registered, `@using Klyroo.Form` is in `_Imports.razor` and the stylesheets are loaded. Names such as `accounts`, `orders` and `WorkspaceDirectory` stand for your own services. A form that is only known at runtime, such as one stored as JSON, is covered on its own page: [Forms defined at runtime](runtime-forms.md).

- [Declare a form from a C# model](#declare-a-form-from-a-c-model)
- [Validate a field with custom rules](#validate-a-field-with-custom-rules)
- [Report a server error on a field](#report-a-server-error-on-a-field)
- [Check a value against a service while the user types](#check-a-value-against-a-service-while-the-user-types)
- [Save from the component and keep the form busy](#save-from-the-component-and-keep-the-form-busy)
- [Show and require fields conditionally](#show-and-require-fields-conditionally)
- [Compute a field from others](#compute-a-field-from-others)
- [Load the options of a field](#load-the-options-of-a-field)
- [Build a multi-step wizard](#build-a-multi-step-wizard)
- [Build a settings page with sections](#build-a-settings-page-with-sections)
- [Open a form in a dialog from anywhere](#open-a-form-in-a-dialog-from-anywhere)
- [Edit repeatable rows](#edit-repeatable-rows)
- [Prefill and reset a form](#prefill-and-reset-a-form)
- [Lay out the fields yourself](#lay-out-the-fields-yourself)
- [Add your own control](#add-your-own-control)
- [Upload files](#upload-files)
- [Read the rules from data annotations](#read-the-rules-from-data-annotations)
- [Bind the form to an EditContext](#bind-the-form-to-an-editcontext)
- [Post a form from static server rendering](#post-a-form-from-static-server-rendering)
- [Drive a form whose type you do not know](#drive-a-form-whose-type-you-do-not-know)
- [Test your forms](#test-your-forms)
- [Things to know when binding a model](#things-to-know-when-binding-a-model)

## Declare a form from a C# model

Goal: declare a form from a C# class, read and write its values as the types of the members, and receive the class back on submit.

`FormSchema.For<TModel>` declares the form once, the builder returns a handle for each field, and a `FormController<TModel>` reads and writes values through those handles. The schema and the controller live in `Klyroo.Form.Core` and work in a test, a view model or a console app; `KlyFormEngine<TModel>` and `KlyFormPage<TModel>` render them in Blazor.

```csharp
public sealed class Order
{
    public string Customer { get; set; } = "";
    public bool IsCompany { get; set; }
    public string? CompanyName { get; set; }
    public int Seats { get; set; } = 1;
    public Plan Plan { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
}

public sealed class OrderLine
{
    public string Product { get; set; } = "";
    public int Qty { get; set; } = 1;
}

public enum Plan { Free, Team, Business }
```

```csharp
public static readonly FormSchema<Order> Schema = FormSchema.For<Order>(s =>
{
    s.Title = "New order";
    s.Field(o => o.Customer, f => f.Required().MaxLength(80));
    var company = s.Field(o => o.IsCompany, f => f.AsSwitch());
    s.Field(o => o.CompanyName, f => f.Required(c => c.Get(company)).VisibleWhen(c => c.Get(company)));
    s.Field(o => o.Seats, f => f.Range(1, 500));
    s.Field(o => o.Plan, f => f.AsRadio());
    s.List(o => o.Lines, row =>
    {
        row.Field(l => l.Product, f => f.Required());
        row.Field(l => l.Qty, f => f.Range(1, 999));
    }, addLabel: "Add line");
});
```

A field is a handle, not a string key. A later condition points at an earlier field through the captured local (`company` above), and code outside the builder gets a handle with `schema.Field(o => o.Seats)`. The handle of a list is `schema.List(o => o.Lines)`, and the handle of a multiple choice is `schema.MultiSelect(o => o.Roles)` (a field of `IReadOnlyList<TElement>`, which `schema.Field<IReadOnlyList<Role>>(o => o.Roles)` also finds). `schema.Field(o => o.Roles)` throws, because a `List<Role>` member is not a field of `List<Role>`, and its message names `MultiSelect` and `List`. `Required(...)`, `VisibleWhen(...)`, `DisabledWhen(...)`, `Default(...)`, `OnChange(...)` and `Rule(...)` take the controller or the value typed as the member, so there are no casts. Settings that only fit some kinds of value are extension methods on the builder, constrained on the type of the value: `AsTextarea()`, `AsPassword(...)`, `AsPhone()`, `AsColor()` and `MaxLength` exist for a string, `Range`, `StepBy` and `AsSlider()` for numbers, `AsRating()` for an integer, `AsSwitch()` for a boolean, `Options(...)`, `AsRadio()` and `OnCreateOption(...)` for any value, and `Accept(...)` and `MaxFileSize(...)` for files. A wrong kind does not compile.

Drive it with a controller:

```csharp
var form = new FormController<Order>(schema, new Order { Customer = "Ada" });

form.Set(schema.Field(o => o.IsCompany), true);
form.Set(schema.Field(o => o.CompanyName), "Analytical Engines");
var seats = form.Get(schema.Field(o => o.Seats));                // int

var saved = await form.SubmitAsync(async (order, ct) =>
{
    // order is an Order, written from the values of the form
    return await orders.SaveAsync(order, ct);
});
```

What happens when `SubmitAsync(save, target)` runs:

1. The field rules run, waiting for asynchronous ones.
2. The values are written into `target`, or into a new model when there is none, and every conversion is checked before the first member is set.
3. The model checks (`s.Validate((order, errors) => errors.Add(o => o.Seats, "..."))`, and the attributes in [Read the rules from data annotations](#read-the-rules-from-data-annotations)) run on that model, then `OnBeforeSubmit` and `OnSubmit`.
4. `save` runs inside the submit lifecycle, so `IsSubmitting` stays true while it works. When a step fails, or `save` returns `false` or throws, the members the write changed get their previous values again (a list holds its previous items and a row its previous cells) and the form stays dirty. Members the form did not write are not touched, and nothing your hooks or your save step did is undone: `OnBeforeSubmit`, `OnSubmit` (which runs before `save`, so its side effects stay when the save fails) and `save` itself are yours to compensate. On success the baseline is retaken.

### Nested objects, multiple choice and fields outside the model

`Group` lays out the fields of an object member, `MultiSelect` holds several chosen values, and `s.Field<TValue>("key", ...)` declares a field the form has and the model does not, such as the acceptance of terms:

```csharp
public sealed class Team
{
    public string Name { get; set; } = "";
    public Address Office { get; set; } = new();
    public List<Role> Roles { get; set; } = [];
}

public enum Role { Admin, Editor, Viewer }

public sealed class TeamForm
{
    public TeamForm()
    {
        FormField<Team, bool> terms = null!;
        Schema = FormSchema.For<Team>(s =>
        {
            s.Field(m => m.Name, f => f.Required());
            s.Group(m => m.Office, g =>
            {
                g.Field(a => a.Street);
                g.Field(a => a.City, f => f.Required());
            }, label: "Office");
            s.MultiSelect(m => m.Roles, [
                new FormOption<Role>(Role.Admin, "Administrator"),
                new FormOption<Role>(Role.Editor, "Editor"),
                new FormOption<Role>(Role.Viewer, "Viewer"),
            ]);
            terms = s.Field<bool>("terms", f => f.Required());   // a field the form has and the model does not
        });
        Terms = terms;
    }

    public FormSchema<Team> Schema { get; }

    public FormField<Team, bool> Terms { get; }
}
```

### Cards, tabs, notes and buttons

`Card` and `Tabs` lay fields out without changing the model, and `Heading`, `Info`, `Divider` and `Button` add what is not a field:

```csharp
public sealed class Profile
{
    public string Name { get; set; } = "";
    public string Bio { get; set; } = "";
    public bool Newsletter { get; set; }
    public string? NewsletterEmail { get; set; }
}

public static class ProfileForm
{
    public static readonly FormSchema<Profile> Schema = FormSchema.For<Profile>(s =>
    {
        s.Info("visibility", "Your name and your bio are public.", title: "Visible to everyone", tone: FormInfoTone.Warning);
        s.Tabs("areas", tabs => tabs
            .Tab("identity", "Identity", tab =>
            {
                tab.Field(m => m.Name, f => f.Required());
                tab.Field(m => m.Bio, f => f.AsTextarea());
            })
            .Tab("mail", "E-mail", tab =>
            {
                var newsletter = tab.Field(m => m.Newsletter, f => f.AsSwitch());
                tab.Field(m => m.NewsletterEmail, f => f.VisibleWhen(c => c.Get(newsletter)));
                tab.Divider("line");
                tab.Button("stop", "Stop every e-mail", form =>
                {
                    form.Set(newsletter, false);
                    return Task.CompletedTask;
                });
            }));
    });
}
```

- The `FormTabsBuilder` that `Tabs` gives declares one tab per `Tab(...)` call, and a tab takes a `visibleWhen` like a card.
- On the keyboard, the Tab key goes to the open tab, then into its fields. The left and right arrows open the next tab (they follow the direction of the page, so they are mirrored in a right-to-left one), Home the first and End the last.
- The `tone` of an `Info` block is a `FormInfoTone`: `Neutral` (the default), `Info`, `Success`, `Warning` or `Error`.
- A button runs your code with the controller and never submits the form.

### Share a part of a form between schemas

The form, a step, a section, a group, a card and a tab are declared with the same methods, those of `FormScopeBuilder<TModel, THolder>`, where `THolder` is the type whose members the block declares. A method that takes one declares the same fields wherever the type appears:

```csharp
public static class SharedFields
{
    public static void PostalAddress<TModel>(this FormScopeBuilder<TModel, PostalAddress> scope)
    {
        scope.Field(a => a.Street, f => f.Required());
        scope.Field(a => a.City, f => f.Required());
        scope.Field(a => a.Zip, f => f.ShortCode(10));
    }

    public static FormFieldBuilder<TModel, string> ShortCode<TModel>(this FormFieldBuilder<TModel, string> field, int length) =>
        field.MaxLength(length).Autocomplete("off");
}

public sealed class PostalAddress
{
    public string Street { get; set; } = "";
    public string City { get; set; } = "";
    public string Zip { get; set; } = "";
}

public sealed class Shipment
{
    public PostalAddress From { get; set; } = new();
    public PostalAddress To { get; set; } = new();
}

public static class ShipmentForm
{
    public static readonly FormSchema<Shipment> Schema = FormSchema.For<Shipment>(s =>
    {
        s.Group(m => m.From, group => group.PostalAddress(), label: "From");
        s.Group(m => m.To, group => group.PostalAddress(), label: "To");
    });
}
```

`FormFieldBuilder<TModel, TValue>` is the builder of one field, so `ShortCode` above is a setting of your own. A column of a repeatable list has its own builder, `FormCellBuilder<TModel, TItem, TValue>`, whose conditions and rules receive the row. What the two have in common is in their base, `FormFieldBuilderBase<TModel, TValue, TBuilder>`: write a setting on it to use it on both.

```csharp
public static class SharedSettings
{
    public static TBuilder Reference<TModel, TBuilder>(this FormFieldBuilderBase<TModel, string, TBuilder> field)
        where TBuilder : FormFieldBuilderBase<TModel, string, TBuilder> =>
        field.MaxLength(12).Placeholder("REF-0000").Rule(value => value.Length == 0 || value.StartsWith("REF-", StringComparison.Ordinal), "Start with REF-");
}
```

`f.Reference()` then works in `s.Field(...)` and in `row.Field(...)`. The other builders are:

| Builder | Where you get it |
| :--- | :--- |
| `FormSchemaBuilder<TModel>` | `FormSchema.For`: a scope, plus the steps, the sections, the hooks and the settings of the form |
| `FormGroupBuilder<TModel, THolder>` | `Group`, `Card`, `Tab`, `Step` and `Section`: a scope |
| `FormRowBuilder<TModel, TItem>` | `List`: the columns of a row |
| `FormCellBuilder<TModel, TItem, TValue>` | `row.Field(...)` in a `List`: one column |

### Render the model in Blazor

`KlyFormEngine<TModel>` renders a `FormSchema<TModel>` with the header, the stepper, the fields and the actions, and `KlyFormPage<TModel>` renders a schema with sections as a page. Give either a `Schema` and a `Model`, or a `FormController<TModel>` through `Form` when you need to read the form from code. Razor infers `TModel` from `Schema`, `Model`, `Form` or `OnSave`, so the markup usually names no type:

```razor
<KlyFormEngine Schema="_schema" Model="_order" OnSave="SaveAsync" OnCancel="Cancelled" />
```

- `Model` is the object the form edits. Its values start the form, and a submit writes the values back into it, all or nothing: if validation, the model checks, `OnBeforeSubmit` or `OnSave` fails, the members the write changed get their previous values again. Members the form does not show (an `Id`, a `CreatedAt`) are not touched. Without a `Model` every submit creates a new `TModel`. A different `Model` instance reloads the form and drops unsaved edits; the same instance does not.
- `OnSave` is `Func<TModel, FormController<TModel>, CancellationToken, Task<bool>>`, called with the model and the controller of the form after validation and the hooks passed, while the form is still submitting. Return `false` to keep the edits and the form open after reporting the reason with `SetError` or `SetFormError`. `OnSubmit` is `EventCallback<TModel>`, raised afterwards, on success only, with the same model. `OnCancel` is an `EventCallback` and shows the Cancel button when it is bound.
- Keep the schema in a field or a static member. A new `FormSchema<TModel>` instance makes the component start a new controller.
- A method group given to `OnSubmit` (`OnSubmit="Saved"`) stops Razor from inferring `TModel` and fails with a conversion error: write the type, `<KlyFormEngine TModel="Order" ... OnSubmit="Saved" />`. The same happens with a lambda.
- The `Model` parameter is nullable, so a `Model="_order"` where `_order` is declared `Order?` makes Razor infer `Order?` as the type and warn about the schema. Declare the field non-null, or write `Model="_order!"`.
- A failed submit moves focus to the first invalid field or to the error summary, labels point at their control, and descriptions, help and errors are tied to it with `aria-describedby`. `KlyFormErrorSummary` and `KlyFormNavigationGuard` take a `FormController<TModel>` (their `Form` is an `IFormRuntime`).

To lay the fields out yourself, see [Lay out the fields yourself](#lay-out-the-fields-yourself).

## Validate a field with custom rules

Goal: reject a value that passes the built-in checks, and choose when the error appears.

```csharp
public sealed class Signup
{
    public string Username { get; set; } = "";
    public int Age { get; set; } = 18;
    public string Password { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
    public bool AcceptTerms { get; set; }
}

public static class SignupForm
{
    public static readonly FormSchema<Signup> Schema = FormSchema.For<Signup>(s =>
    {
        s.FormKey = "signup";
        s.Field(m => m.Username, f => f
            .Required()
            .MaxLength(20)
            .Trigger(FormValidationTrigger.Input)
            .Rule(name => name.Length >= 3, "Use at least 3 characters")
            .Rule(name => name.All(c => char.IsLetterOrDigit(c) || c == '-'), "Use letters, digits and dashes only"));
        s.Field(m => m.Age, f => f.Range(18, 120));
        var password = s.Field(m => m.Password, f => f
            .Required()
            .AsPassword(
                new FormPasswordRequirement("length", "Use at least 12 characters", p => p.Length >= 12),
                new FormPasswordRequirement("digit", "Use at least one digit", p => p.Any(char.IsDigit))));
        s.Field(m => m.ConfirmPassword, f => f
            .AsPassword()
            .DependsOn(password)
            .Rule((value, form) => value == form.Get(password), "Passwords differ"));
        s.Field(m => m.AcceptTerms, f => f.Required(message: "You must accept the terms"));
    });
}
```

`Required`, number bounds (`Range`), `MaxLength`, password requirements and `Rule` run in that order on each validation, and the first failure becomes the error. For a field that is empty and required, only the required message is reported. A `Required` checkbox or switch must be checked, so `Required()` is enough for a consent box, and `Required(message: "...")` gives it a message of your own.

Rules also run when the value is empty and the field is not required. The rule then receives the default of the type: `""` for a string, `0` for an int. Write rules that accept it, or reject it on purpose.

`Trigger` decides when a field is validated while the user edits it. `Blur` (the default) starts validating when the control first loses focus and then validates on every change, `Input` validates from the first change, and `Submit` waits for `Validate()` or a submit. Errors only show for touched fields, and `Validate()` and `SubmitAsync()` touch every field they check.

Rules that read another field, such as a confirmation that compares itself with the password, stay correct while the user edits the other field. After every change the controller validates again the touched fields that currently show an error, so a stale "Passwords differ" disappears when the password is changed to match. It cannot guess that an untouched-looking valid field became invalid, so name the fields your rules read with `DependsOn(handle)`, as `ConfirmPassword` does above: a change of `Password` validates `ConfirmPassword` again once the user has touched it, so the mismatch appears and clears as soon as the other field changes. A field the user has not touched yet stays quiet, and a field with `Trigger(FormValidationTrigger.Submit)` still waits for submission. `Required(condition)` follows the same rule: its error disappears when the condition stops holding, and appears on a touched field when you list the field the condition reads in `DependsOn`.

### Check the model as a whole

A rule belongs to one field. For a check that reads the whole model, use `Validate` on the schema. It runs on submit, once every field is valid, with the model the values were written into, and reports through a `FormModelErrors<TModel>`:

```csharp
public sealed class Booking
{
    public DateOnly Arrival { get; set; }
    public DateOnly Departure { get; set; }
    public int Guests { get; set; } = 1;
    public int Rooms { get; set; } = 1;
}

public static class BookingForm
{
    public static readonly FormSchema<Booking> Schema = FormSchema.For<Booking>(s =>
    {
        s.Field(m => m.Arrival);
        var departure = s.Field(m => m.Departure);
        s.Field(m => m.Guests);
        s.Field(m => m.Rooms);
        s.Validate((booking, errors) =>
        {
            if (errors.IsActive(departure) && booking.Departure <= booking.Arrival)
                errors.Add(departure, "Leave at least one day after you arrive");
            if (booking.Rooms > booking.Guests)
                errors.Add("There are more rooms than guests");
        });
    });
}
```

`Add` takes a handle, a member (`errors.Add(m => m.Rooms, "...")`) or its name as text, and without one the error belongs to the form as a whole. `IsActive` tells whether a field is in effect: leave a hidden field alone, since its value is not the user's.

`s.ValidateMode` turns kinds of checks off for the whole form. It is a `FormValidationMode`: `All` (the default), `RequiredOnly`, `ValidatorsOnly` or `None`, for example to let a user save an unfinished draft with the same fields.

### Check the model with a service or another library

`s.ValidateAsync` is the same check for code that waits, such as a question to your server. It runs after every `Validate` and only when they found nothing, so your server is not asked about a model that is already wrong:

```csharp
s.ValidateAsync(async (booking, errors, ct) =>
{
    if (!await rooms.AreFreeAsync(booking.Arrival, booking.Departure, booking.Rooms, ct))
        errors.Add("There are not enough free rooms on these days");
});
```

A check that several forms share, or that needs the services of the user, is a class. Implement `IFormValidator<TModel>`, register it and name it in the schema. It is asked for on each submit from the services of the form, so it can depend on a scoped service such as a database context:

```csharp
public sealed class BookingValidator(RoomStore rooms) : IFormValidator<Booking>
{
    public async ValueTask ValidateAsync(Booking model, FormModelErrors<Booking> errors, CancellationToken cancellationToken)
    {
        if (!await rooms.AreFreeAsync(model.Arrival, model.Departure, model.Rooms, cancellationToken))
            errors.Add("There are not enough free rooms on these days");
    }
}

// Program.cs
builder.Services.AddScoped<BookingValidator>();

// The schema
s.ValidateWith<BookingValidator>();
```

The components give the form its services. Without a component, set `FormController<TModel>.Services`, or pass an object with `s.ValidateWith(validator)`.

The same interface runs the validators of another library. This one is for FluentValidation, and works for every model:

```csharp
public sealed class FluentFormValidator<TModel>(IValidator<TModel> validator) : IFormValidator<TModel>
{
    public async ValueTask ValidateAsync(TModel model, FormModelErrors<TModel> errors, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(model, cancellationToken);
        foreach (var failure in result.Errors) errors.Add(failure.PropertyName, failure.ErrorMessage);
    }
}

// Program.cs
builder.Services.AddScoped<IValidator<Booking>, BookingRules>();
builder.Services.AddScoped(typeof(FluentFormValidator<>));

// The schema
s.ValidateWith<FluentFormValidator<Booking>>();
```

`errors.Add` reads the names such a library gives: `Arrival`, `Address.City`, and `Lines[0].Sku` for a cell of a repeatable list. A name that matches no field makes the error one of the form, so nothing is lost.

### Give the fields of a form common settings

A convention is a `FormFieldConvention`: a method that receives each field declared from a member and adjusts it. It runs after the defaults of the member type and before the settings of the `Field` call, so what you write on a field always wins:

```csharp
public static class Conventions
{
    public static void Limits(FormFieldConventionContext field)
    {
        if (field.Member.Type == typeof(string))
            field.SetMaxLength(200);
        if (field.Member.Name.EndsWith("Code", StringComparison.Ordinal))
            field.SetPattern("^[A-Z0-9]+$", "Use capital letters and digits");
    }
}

public sealed class Voucher
{
    public string VoucherCode { get; set; } = "";
    public string Reason { get; set; } = "";
}

public static class VoucherForm
{
    public static readonly FormSchema<Voucher> Schema = FormSchema.For<Voucher>(s =>
    {
        s.Convention(Conventions.Limits);
        s.Field(m => m.VoucherCode, f => f.Required());
        s.Field(m => m.Reason, f => f.MaxLength(500));   // wins over the convention
    });
}
```

`field.Member` is a `FormMemberInfo`: the key, the name, the type and the `PropertyInfo` of the member, so a convention can read your own attributes. It applies to every field of the form, wherever you declare it. [Data annotations](#read-the-rules-from-data-annotations) are read by one.

## Report a server error on a field

Goal: check a value against a service on submit and show the result on the field.

```csharp
// accounts is your own service
public static readonly FormSchema<Registration> Register = FormSchema.For<Registration>(s =>
{
    s.FormKey = "register";
    var email = s.Field(m => m.Email, f => f.Required());
    s.OnBeforeSubmit(async (registration, form) =>
    {
        if (await accounts.IsEmailTakenAsync(registration.Email))
        {
            form.SetError(email, "This email is already registered");
            return false;
        }
        return true;
    });
});
```

`OnBeforeSubmit` runs after local validation passes and before the save step. It receives the model the values were written into and the controller. Returning `false` cancels the submit, `SetError` puts the message on the field through its handle, and the next `Set` on that field clears it. `SubmitAsync()` returns `false` and the form stays dirty: the baseline is only retaken after a successful submit.

Every hook has a form with a `CancellationToken` as its last parameter: `s.OnBeforeSubmit(async (registration, form, ct) => ...)`, and the same for `OnSubmit`, `OnBeforeNext` and `OnBeforePrevious`. Pass it to your service, and see [Cancel a submission](#cancel-a-submission).

`SetError` takes a `blocking` argument. A blocking error makes `Validate()` and `SubmitAsync()` fail until it is cleared, without calling your service again. Use it when you set the error outside of the submit pipeline, for example from `OnBeforeNext` in a wizard. For an error set inside `OnBeforeSubmit`, which already returns `false`, the default is enough.

For a cell of a repeatable list, set the error on its row: `form.Rows(lines)[2].SetError(product, "Out of stock")`. It follows the row when it moves.

`SetFormError(message)` reports a failure that belongs to no field. The next submit clears it, unless you pass `blocking: true`. `ClearErrors(handle)` clears the errors of one field, and `ClearErrors()` clears every error.

## Check a value against a service while the user types

Goal: tell the user that a username is taken as soon as they leave the field, without calling the service on every key and without letting a stale answer through.

```csharp
public static readonly FormSchema<Account> AccountForm = FormSchema.For<Account>(s =>
{
    s.Field(m => m.Username, f => f
        .Required()
        .RuleAsync(
            async (username, form, ct) => await accounts.IsUsernameTakenAsync(username, ct) ? "This username is taken" : null,
            debounce: TimeSpan.FromMilliseconds(400)));
});
```

The rule returns the error message, or `null` when the value is valid. It runs after the synchronous checks pass and only for a value that is not empty. Once the field is touched (it loses focus, or `Trigger(FormValidationTrigger.Input)` and it changes), a run starts when the value has stayed unchanged for `debounce`. A newer value cancels the older run through the token and its answer is ignored: the error is only ever the answer for the value on screen. While a run is waiting or running, `form.IsValidating(username)` is `true`, and the components show a spinner and "Checking..." in the header row of the field, on the side opposite the label, and set `aria-busy` on it. The header of a field with asynchronous rules always holds that status element (`data-slot="form-field-status"`, `role="status"`, empty while no check runs, one line high), so starting or ending a check never moves what is below the field, such as a submit button the user presses as the field loses focus; the spinner and the text are in `data-slot="form-field-pending"` inside it while a check runs. A field with no label gets that one-line header for the status alone. In .NET MAUI the "Checking..." line stays in the layout of the field and is only shown during a check.

`SubmitAsync()` and `NextStepAsync()` wait for the rules of the fields they validate, keep `IsSubmitting` set meanwhile, and fail if a rule returns a message. A run that already called the service with the current value is joined, not repeated, and an answer that is already known is reused. `await form.ValidateAsync()` does the same without submitting; the synchronous `Validate()` only uses the answers that are already known.

If the service is unreachable during a background run, the exception is swallowed and the field simply stays unchecked: the user can still fix other fields, and `SubmitAsync()` runs the rule again and lets the exception reach your code, like any other hook that throws, including an `OperationCanceledException` the rule raises on its own (the timeout of an `HttpClient`). A value that is edited while its rule runs is checked again, and a submit never succeeds with a value no rule has seen: if results keep going stale, `SubmitAsync()` returns `false`. An edit that replaces a running rule cancels it silently, never as an `OperationCanceledException` from `SubmitAsync()` or `ValidateAsync()`. Dispose the controller (`FormController<TModel>` is `IDisposable`) when you are done with it, which cancels the runs still pending; the components do it for the controller they create, and `FormService` for the form it closes. On a column of a repeatable list, a rule runs for each row ([Make a cell depend on its row](#make-a-cell-depend-on-its-row)). In a host without a synchronization context (a console app, a test), background runs finish on a thread-pool thread, and `Changed` is raised there.

## Save from the component and keep the form busy

Goal: call your API when the user submits, show a saving state while it runs, keep the edits when it fails and report the failure.

```razor
@page "/profile/edit"
@rendermode InteractiveServer
@inject IProfiles Profiles
@inject NavigationManager Nav

<KlyFormEngine TModel="Profile" Schema="Schemas.Profile" Model="_profile" OnSave="SaveAsync" OnSubmit="Saved" />

@code {
    private readonly Profile _profile = new() { Name = "Ada", Email = "ada@example.com" };

    private async Task<bool> SaveAsync(Profile profile, FormController<Profile> form, CancellationToken ct)
    {
        var result = await Profiles.SaveAsync(profile, ct);
        if (result.Conflict)
        {
            form.SetFormError("Someone else changed this profile. Reload it and try again.");
            return false;
        }
        return true;
    }

    private void Saved(Profile profile) => Nav.NavigateTo("/profile");
}
```

`OnSave` runs inside `FormController<TModel>.SubmitAsync`, after validation and the schema hooks, while `IsSubmitting` is still `true`: the button shows its saving state, a second submit is refused, and Back, Reset and Cancel are disabled. When it returns `true` the dirty snapshot is retaken, so `IsDirty` turns `false` and `OnSubmit` is raised. When it returns `false`, or throws, the snapshot is kept: the edits stay dirty, the model gets its previous values back, and the user can fix and resubmit. The token is cancelled when the component is disposed. The handler receives the controller, so it can report an error whether the component made the controller or the page passed its own in `Form`.

While the form submits, every field is disabled (`IsDisabled(field)` reports `true` for all of them while `IsSubmitting` is `true`), so the user cannot change values that are being validated or saved. If `OnSave`, an asynchronous rule, a hook or `OnSubmit` throws, the component logs the exception through `ILogger` and shows a form-level notice ("Something went wrong. Try again.", in the locale) instead of letting it end the Blazor Server circuit; `IsSubmitting` resets, the edits stay, and the notice goes away with the next attempt. After a successful save, the baseline is the set of values the handler received: an edit made from code while it ran stays dirty.

`OnSubmit` on its own runs after the submission is already over (`IsSubmitting` is `false`, the form is clean), so it is the place to navigate, not to save. Without the component, the same lifecycle is `await form.SubmitAsync(async (model, ct) => (await api.SaveAsync(model, ct)).Ok, target, ct)`.

`SetFormError` reports a failure that belongs to no field. It is listed in the error summary at the top of the form, and the next submit or Next clears it. With `blocking: true` it keeps `Validate()` failing until you call `ClearErrors()` (or `Reset`). After a failed submit or Next, the summary lists every field error as a button that focuses the field, a polite live region announces the count and the first error, and focus moves to the first invalid field (or to the summary when only form-level errors remain).

## Show and require fields conditionally

Goal: show a field only for some answers, and make another required depending on a third.

```csharp
public enum AccountType { Personal, Business }

public sealed class Billing
{
    public AccountType AccountType { get; set; }
    public string Company { get; set; } = "";
    public string Country { get; set; } = "";
    public string VatNumber { get; set; } = "";
}

public static class BillingForm
{
    public static readonly FormSchema<Billing> Schema = FormSchema.For<Billing>(s =>
    {
        s.FormKey = "billing";
        var type = s.Field(m => m.AccountType, f => f.AsRadio());
        s.Field(m => m.Company, f => f
            .Required()
            .VisibleWhen(c => c.Get(type) == AccountType.Business));
        var country = s.Field(m => m.Country, f => f.Default("FR"));
        s.Field(m => m.VatNumber, f => f
            .VisibleWhen(c => c.Get(type) == AccountType.Business)
            .Required(c => c.Get(country) != "US")
            .DependsOn(country)
            .TransformOutput(vat => vat.Replace(" ", "").ToUpperInvariant()));
    });
}
```

A field whose `VisibleWhen` returns `false` is not rendered, is skipped by validation and is not written into the model. Its value stays in the form state, so it comes back if the user changes their mind, and the member keeps the value it had. `Required(condition)` is evaluated on each validation; `DependsOn(country)` makes a touched `VatNumber` show or clear its error as soon as the country changes. Handles such as `type` and `country` are the captured locals the builder returned: the conditions are typed (`c.Get(type) == AccountType.Business`), so a renamed member or a wrong comparison does not compile.

`TransformOutput` changes the value only on its way into the model, here to normalize a VAT number. The form keeps what the user typed, so the field does not change under their cursor: `controller.CreateModel().VatNumber` is `FR12345` while `controller.Get(vat)` is still `fr 12 345`.

A `Card` or a `Tab` takes `visibleWhen` and hides its children too, with the same effect: they are not validated and not written, and their values stay in the form state. So `Company` and `VatNumber` can share a single condition:

```csharp
public sealed class BillingCard
{
    public static readonly FormSchema<Billing> Schema = FormSchema.For<Billing>(s =>
    {
        var type = s.Field(m => m.AccountType, f => f.AsRadio());
        s.Card("business", "Business details", card =>
        {
            card.Field(m => m.Company, f => f.Required());
            card.Field(m => m.VatNumber);
        }, visibleWhen: c => c.Get(type) == AccountType.Business);
    });
}
```

## Compute a field from others

Goal: show the total of an order while the user fills it in, and save it with the order.

```csharp
public sealed class Order
{
    public List<OrderLine> Lines { get; set; } = [];
    public decimal Shipping { get; set; } = 5m;
    public decimal Total { get; set; }
}

public sealed class OrderLine
{
    public string Product { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public decimal Price { get; set; }
    public decimal Amount { get; set; }
}

public static class OrderForm
{
    public static readonly FormSchema<Order> Schema = FormSchema.For<Order>(s =>
    {
        FormField<OrderLine, decimal> amount = null!;
        var lines = s.List(m => m.Lines, row =>
        {
            row.Field(l => l.Product);
            var quantity = row.Field(l => l.Quantity);
            var price = row.Field(l => l.Price);
            amount = row.Field(l => l.Amount, f => f.Computed((line, form) => line.Get(quantity) * line.Get(price)));
        });
        var shipping = s.Field(m => m.Shipping);
        s.Field(m => m.Total, f => f
            .Computed(form => form.Rows(lines).Sum(line => line.Get(amount)) + form.Get(shipping))
            .Rule(total => total <= 10_000m, "Call us for an order of this size"));
    });
}
```

The value is computed when the form starts and after every change, before the rules run and before `OnChange`, so they and every condition read the new one. A computed field may read others, in any order. There is nothing to list in `DependsOn`. The function must only read, and give the same answer until a field changes: a field that reads itself, directly or through another one, throws an `InvalidOperationException` that names it.

The user can read, select and copy the value of an input but not change it: the input is `readonly`. A control without that state, such as a switch or a select, is disabled. Everything else that writes the field is ignored: `Set`, a posted value, a restored draft, an agent. The value is written into the model like any other. Add `OmitFromOutput()` when the value is only there to be seen.

A computed field is for a value the form can work out at once. To suggest a value that the user may change, use `OnChange` on the field it comes from.

## Load the options of a field

Goal: load the countries from your API, and the cities of the chosen country, without writing the loading and failure states yourself.

```csharp
public static FormSchema<Address> Create(IPlaces places) => FormSchema.For<Address>(s =>
{
    var country = s.Field(m => m.Country, f => f
        .OptionsAsync(async (form, ct) => [.. (await places.GetCountriesAsync(ct)).Select(c => new FormOption<string>(c.Code, c.Name))]));
    s.Field(m => m.City, f => f
        .Required()
        .OptionsAsync(async (form, ct) => [.. (await places.GetCitiesAsync(form.Get(country), ct)).Select(c => new FormOption<string>(c.Id, c.Name))])
        .DependsOn(country));
});
```

The load starts when the field is shown. Name the fields it reads with `DependsOn`: when one of them changes, the options load again, and a choice that the new ones do not offer is emptied. The options are kept for each set of values, so choosing France again does not ask your server again, and ten rows with the same product load their sizes once. A load that nobody needs any more is cancelled through the token.

| While | The field |
| :--- | :--- |
| The options load | says so, has `aria-busy`, and keeps its value |
| The load failed | says so, with a button to try again, and keeps its value. The exception goes to the log, not to the page |
| The form is submitted | the submission waits for the options of a value that changed, because the choice may have to go |
| The page renders without interactivity | the page waits for the options, and a post checks the posted choice against those of the posted values |

`form.ReloadOptionsAsync(city)` loads them again, for example after you added a city. `IsLoadingOptions(city)` and `GetOptionsError(city)` are there for a layout of your own. `s.MultiSelect(m => m.Interests, async (form, ct) => ...)` loads the options of a multiple choice. In a repeatable list, `OptionsAsync` receives the row first and `DependsOnColumns` names the columns it reads.

A list with thousands of entries does not belong in a select: use [a control of your own](#add-your-own-control) that searches on the server.

In a test, `await form.LoadOptionsAsync()` waits for everything the form loads. It returns `false` when a load failed, and so does `ReloadOptionsAsync`.

## Build a multi-step wizard

Goal: split a long form into steps, skip one that does not apply, and run an async check before moving on.

```csharp
public enum Tier { Free, Team }

public sealed class Onboarding
{
    public string Slug { get; set; } = "";
    public Tier Plan { get; set; }
    public string VatNumber { get; set; } = "";
    public string? Emails { get; set; }
}

public static class OnboardingForm
{
    public static IWorkspaceDirectory WorkspaceDirectory = new FakeDirectory();

    public static readonly FormSchema<Onboarding> Schema = Create();

    private static FormSchema<Onboarding> Create()
    {
        FormField<Onboarding, string> slug = null!;
        FormField<Onboarding, Tier> plan = null!;

        return FormSchema.For<Onboarding>(s =>
        {
            s.FormKey = "onboarding";
            s.Title = "Create your workspace";
            s.Step("workspace", "Workspace", step =>
            {
                slug = step.Field(m => m.Slug, f => f.Required().Label("Address"));
                plan = step.Field(m => m.Plan, f => f.AsRadio());
            });
            s.Step("billing", "Billing", step =>
            {
                step.Field(m => m.VatNumber, f => f.Required().Label("VAT number"));
            }, skipWhen: c => c.Get(plan) == Tier.Free);
            s.Step("invite", "Invite", step =>
            {
                step.Field(m => m.Emails, f => f.AsTextarea().Label("Teammates"));
            });
            s.OnBeforeNext(async (form, stepIndex) =>
            {
                if (stepIndex != 0) return true;
                var taken = await WorkspaceDirectory.IsTakenAsync(form.Get(slug)!);
                if (taken) form.SetError(slug, "This address is taken", blocking: true);
                return !taken;
            });
        });
    }
}
```

```razor
@page "/onboarding"
@rendermode InteractiveServer

<KlyFormEngine TModel="Onboarding" Schema="OnboardingForm.Schema" SubmitLabel="Finish" OnSubmit="Finish" />

@if (_created is not null)
{
    <p>Created @_created</p>
}

@code {
    private string? _created;

    private void Finish(Onboarding onboarding) => _created = onboarding.Slug;
}
```

Each `s.Step(key, title, configure)` declares one step, and the fields declared inside belong to it. A step's `skipWhen` and `s.OnBeforeNext(...)` take the controller, so they read values through handles. The handles of the first steps are captured in locals declared before `FormSchema.For` (the builder runs the step lambdas as it goes, so they are assigned by the time a condition runs). The controller validates only the current step when the user presses Next, then runs `OnBeforeNext` with the index of the step being left. Returning `false` keeps the user on the step. A step whose `skipWhen` returns `true` is passed over in both directions, and the stepper does not list it. If the steps after the current one are all skipped, the current step is the last one: the engine shows the submit button there instead of Next, and `OnBeforeNext` does not run, which is why the check on the address above sits on a step that a third step follows. A form whose first step is skipped starts on the next one.

`SubmitAsync()` validates the fields of the steps that are not skipped, and fields of skipped steps are not written into the model. A field in a skippable step can therefore be `Required`, as `VatNumber` is: a user on the free plan never sees the billing step and is never asked for a VAT number. In code, `NextStepAsync()`, `PreviousStepAsync()`, `CurrentStepKey`, `IsFirstStep` and `IsLastStep` drive and read the wizard.

The error in `OnBeforeNext` is blocking: pressing Next again fails validation straight away, without another call to the directory, until the user edits `Slug`.

## Build a settings page with sections

Goal: show every group of settings on one page, with a completion status per section and a guard against leaving with unsaved changes.

```razor
@page "/settings"
@rendermode InteractiveServer
@inject IWorkspaces Workspaces

<KlyFormNavigationGuard Form="_form" />
<KlyFormPage Form="_form" Model="_settings" OnSave="SaveAsync" />

@code {
    private readonly Settings _settings = new() { Name = "Acme", Domain = "acme.example" };

    private static readonly FormSchema<Settings> _schema = FormSchema.For<Settings>(s =>
    {
        s.FormKey = "settings";
        s.Title = "Workspace settings";
        s.Section("general", "General", section =>
        {
            section.Field(m => m.Name, f => f.Required().Label("Workspace name"));
            section.Field(m => m.Domain, f => f.Required());
        });
        s.Section("notes", "Notes", section =>
        {
            section.Field(m => m.Description);
        }, optional: true);
    });

    private readonly FormController<Settings> _form;

    public SettingsPage() => _form = new(_schema, _settings);

    private async Task<bool> SaveAsync(Settings settings, FormController<Settings> form, CancellationToken ct)
    {
        await Workspaces.SaveAsync(settings, ct);
        return true;
    }
}
```

`KlyFormPage<TModel>` renders a schema whose fields are declared in `s.Section(key, label, configure, optional: ...)` blocks. The page passes a controller through `Form` because `KlyFormNavigationGuard` needs the same controller; with no guard, `Schema` and `Model` are enough. It lists the sections in a sidebar with a status: `Complete`, `Pending` (a required field is empty), `Invalid` (a field has an error) or `Optional` (the section is marked optional and empty). Each section has its own Reset button once one of its fields has changed, and in code `ResetSection(key)` does the same. `GetSectionStates()` returns one `FormPageSectionState` per visible section, with its `FormPageSectionStatus`, the number of required fields and how many are still empty, which is what a progress line of your own needs:

```csharp
public static class SectionProgress
{
    public static string Describe<TModel>(FormController<TModel> form)
    {
        var sections = form.GetSectionStates();
        var ready = sections.Count(s => s.Status is FormPageSectionStatus.Complete or FormPageSectionStatus.Optional);
        return $"{ready} of {sections.Count} sections ready, {sections.Sum(s => s.MissingCount)} fields to fill in";
    }
}
```

The controller is created with the model, so the form starts clean and `IsDirty` turns `true` on the first edit. `KlyFormNavigationGuard` is a `NavigationLock` that follows the controller. It subscribes to `Changed` and re-renders itself when `IsDirty` flips, which a `NavigationLock` placed on the page cannot do: a page that renders the form through `KlyFormPage<TModel>` never re-renders when the user types, so `ConfirmExternalNavigation="@_form.IsDirty"` on the page stays at the value it had on the first render and the browser prompt never switches on. While the form is dirty the guard asks the browser to confirm leaving the site or closing the tab, and it asks `window.confirm` before in-app navigation, or calls your `ConfirmLeave` (return `true` to leave) if you prefer your own dialog. Because `OnSave` returning `true` retakes the baseline, the guard lets the page navigate after a successful save.

To keep unsaved edits across a reload, store a draft and restore it on the new controller:

```csharp
public static class DraftSample
{
    public static async Task Store(FormController<Settings> form, IDraftStorage storage)
    {
        // while the user edits, for example on form.Changed
        await storage.SetAsync("settings-draft", form.ExportDraft().ToJson());
    }

    public static async Task Load(FormController<Settings> form, IDraftStorage storage)
    {
        // when the page loads, with the controller built from the saved data as before
        if (await storage.GetAsync("settings-draft") is { } json)
        {
            form.RestoreDraft(FormDraft.FromJson(json));
        }
    }
}
```

A draft holds the values the user typed and the current step, not the model: restore it on a controller built from the same data. A restored draft is still dirty, because the baseline is the original data. Files are not part of drafts.

## Cancel a submission

Goal: give up on a slow server after ten seconds, without losing what the user typed.

```csharp
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
try
{
    await form.SubmitAsync((order, ct) => api.SaveAsync(order, ct), order, timeout.Token);
}
catch (OperationCanceledException) when (timeout.IsCancellationRequested)
{
    form.SetFormError("The server takes too long to answer. Try again.");
}
```

`SubmitAsync`, `NextStepAsync` and `PreviousStepAsync` take an optional token. It reaches the asynchronous rules, the hooks that ask for it and the save step. A cancelled call throws `OperationCanceledException` and leaves the form usable: `IsSubmitting` is `false`, the edits stay, the step does not change, the model you passed has its previous values, and nothing counts as a failed submission. The form can be submitted again at once. After `OnSubmit` has started, only the code that receives the token stops for it, because the library cannot undo what your hook already did.

The components pass a token of their own to the same places. It is cancelled when the component goes away, so a request does not outlive its page.

## Open a form in a dialog from anywhere

Goal: open a form in a modal dialog or a side drawer from any component, and continue with the result after the user submits.

Mount one `KlyFormProvider` in the layout, with the render mode of your pages:

```razor
@inherits LayoutComponentBase

@Body

<KlyFormProvider @rendermode="InteractiveServer" />
```

The render mode matters. In the default Blazor Web App the layout is static even when the page is interactive, and a provider without a render mode would then have its own services: the form would not show and `CreateFormAsync` would never complete. When the whole app is interactive (`<Routes @rendermode="InteractiveServer" />` in `App.razor`) or runs in .NET MAUI, write `<KlyFormProvider />`.

Then open a form from any interactive component:

```razor
@page "/projects"
@rendermode InteractiveServer
@inject FormService Forms

<button type="button" @onclick="Create">New project</button>

<ul>
    @foreach (var name in _projects)
    {
        <li>@name</li>
    }
</ul>

@code {
    private readonly List<string> _projects = [];

    private static readonly FormSchema<NewProject> Schema = FormSchema.For<NewProject>(s =>
    {
        s.FormKey = "new-project";
        s.Title = "New project";
        s.Field(m => m.Name, f => f.Required());
    });

    private async Task Create()
    {
        var outcome = await Forms.CreateFormAsync(Schema, mode: FormShellMode.Modal);
        if (outcome.IsCompleted)
        {
            _projects.Add(outcome.Model!.Name);
        }
    }
}
```

`CreateFormAsync<TModel>(schema, model, mode)` shows the form in the provider and returns a task of `FormSubmitOutcome<TModel>`. `TModel` is inferred from the schema, and the model is optional: without one the form creates a new model. The task completes with `IsCompleted` set to `true` and `Model` set to the submitted model after a successful submit (the one you passed with the values written into it, or the new one the form created), or with `IsCompleted` set to `false` and the model you passed, unchanged, if the user cancels. `FormShellMode.Modal` is the default and renders a centered dialog; `Drawer` renders a full-height panel docked to the end of the viewport, and `Fullscreen` covers the whole viewport. The overlay carries the mode in a `data-mode` attribute. It is a native modal dialog from Klyroo.UI (`KlyModal`, `KlySlideover` for `Drawer`), so focus stays inside it, Escape and a click on the backdrop close the form (the task completes with `IsCompleted = false`), and focus returns to the element that opened the form. While the form is saving it cannot be dismissed.

After the `await` the dialog is closed, which suits work that cannot fail. When the server can refuse the data, save in `onSave`: the dialog shows that it saves, and stays open with what the user typed when you return `false`.

```csharp
private async Task Create()
{
    var outcome = await Forms.CreateFormAsync(Schema, onSave: async (project, form, ct) =>
    {
        var response = await Http.PostAsJsonAsync("/api/projects", project, ct);
        if (response.IsSuccessStatusCode) return true;
        form.SetFormError("This name is already used. Choose another one.");
        return false;
    });
    if (outcome.IsCompleted) _projects.Add(outcome.Model!.Name);
}
```

To set more than one of these, pass `FormOverlayOptions<TModel>`. It also names the button, since the same form often says "Create" for a new item and "Save" for an existing one:

```csharp
var outcome = await Forms.CreateFormAsync(Schema, new FormOverlayOptions<NewProject>
{
    Model = project,
    Mode = FormShellMode.Drawer,
    SubmitLabel = "Save",
    OnSave = SaveAsync,
});
```

A form that says the same everywhere sets `s.SubmitLabel = "Create project"` in its schema.

`onSave` receives the model with the values written into it, the controller, on which you report the reason (`SetError` puts it on a field), and a token that is cancelled when the form goes away. When it returns `false` or throws, the model gets its previous values again; a call that throws also shows the general notice of the components. `SubmitActiveFormAsync(ct)` submits the open form from code and runs `onSave` too.

The schema hooks `OnBeforeSubmit` and `OnSubmit` run once per submit. Calling `CreateFormAsync` while another form is open replaces it, and the replaced form's task completes with `IsCompleted` set to `false`, as if the user had closed it. The same happens to an open form when the scope of the service ends (a closed tab in Blazor Server), so your code after the `await` always runs: check `IsCompleted` before you use the model. `AddKlyrooForm()` registers `FormService` and `DynamicFormService` as scoped services, and one `KlyFormProvider` hosts both.

## Edit repeatable rows

Goal: let the user add and remove rows, such as invoice lines, and validate each row.

```csharp
public sealed class Invoice
{
    public List<InvoiceLine> Lines { get; set; } = [];
}

public sealed class InvoiceLine
{
    public int Id { get; set; }
    public string Sku { get; set; } = "";
    public int Qty { get; set; } = 1;
}

public sealed class InvoiceForm
{
    public InvoiceForm()
    {
        FormField<InvoiceLine, string> sku = null!;
        FormField<InvoiceLine, int> qty = null!;
        FormListField<Invoice, InvoiceLine> lines = null!;

        Schema = FormSchema.For<Invoice>(s =>
        {
            s.FormKey = "invoice";
            lines = s.List(m => m.Lines, row =>
            {
                sku = row.Field(l => l.Sku, f => f.Required().MaxLength(12).Label("SKU"));
                qty = row.Field(l => l.Qty, f => f.Range(1, 999).Label("Quantity"));
            },
            addLabel: "Add line",
            configure: f => f
                .Required()
                .Rule(rows => rows.Select(r => r.Sku).Distinct().Count() == rows.Count, "Each SKU can appear once"));
        });
        Lines = lines;
        Sku = sku;
        Qty = qty;
    }

    public FormSchema<Invoice> Schema { get; }
    public FormListField<Invoice, InvoiceLine> Lines { get; }
    public FormField<InvoiceLine, string> Sku { get; }
    public FormField<InvoiceLine, int> Qty { get; }
}
```

`s.List(member, columns, addLabel, configure, itemFactory)` edits a collection member as repeatable rows. The columns are declared with `row.Field(...)`, which returns a handle typed on the row (`FormField<InvoiceLine, string>`), and the list itself has a handle, `FormListField<Invoice, InvoiceLine>`. `KlyFormEngine<TModel>` and `KlyFormPage<TModel>` show an add button (labelled by `addLabel`), the control of each column per cell and a remove button per row. The `configure` argument is the builder of the list field itself, so a rule that spans rows, like the one on `Sku` above, goes there and receives the whole list. `Required()` on the list requires at least one row.

In code, the rows are read and changed through the controller:

```csharp
var invoice = new InvoiceForm();
var form = new FormController<Invoice>(invoice.Schema);

form.AddRow(invoice.Lines);
var row = form.Rows(invoice.Lines)[0];
row.Set(invoice.Sku, "A-1", markTouched: true);
row.Set(invoice.Qty, 2);
var quantity = row.Get(invoice.Qty);                      // int
var skuError = row.GetError(invoice.Sku);                 // null

form.AddRow(invoice.Lines, new InvoiceLine { Sku = "A-1" });  // a row seeded from an item
var saved = await form.SubmitAsync((model, ct) => Task.FromResult(true));
var listError = form.GetError(invoice.Lines);             // Each SKU can appear once

form.RemoveRow(invoice.Lines, 1);
```

`Rows` returns a `FormRow<TItem>` for each row. It stands for the row and not for a position: `row.Index` is where the row is now, and -1 once it was removed. `form.MoveRow(invoice.Lines, 1, 0)` moves a row, with its errors. Each cell is validated with the rules of its column (`Required`, `Range`, `MaxLength` and the others) when you validate or submit, and a cell the user edited is checked as it changes, following the column's `Trigger`. The error shows under the cell, and `row.GetError(column)` reads it. A row remembers the item it was loaded from, so `ApplyTo(model)` and a submit write the edited columns into that same item and keep the members that are not columns (the `Id` above). The [things to know](#things-to-know-when-binding-a-model) describe the supported collection shapes.

### Make a cell depend on its row

Goal: ask for a size only on the lines that sell clothes, offer the sizes of the product of the line, and check each product against the stock.

```csharp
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
```

`row.Field(...)` gives a `FormCellBuilder<TModel, TItem, TValue>`. Its `VisibleWhen`, `DisabledWhen`, `Required`, `Options`, `OptionsAsync`, `Computed`, `Rule`, `RuleAsync` and `OnChange` receive the row, a `FormRow<TItem>`, and then the controller, and they are asked for each row:

- A cell hidden in one row is skipped by validation and left out of the write of that item, which keeps the value it had. The same column stays in the other rows.
- `DependsOnColumns` names the columns a rule reads, so changing one of them checks the cell of that row again. `DependsOn` names fields outside the list.
- Each row runs its own asynchronous rules. The answer belongs to the row, wherever the row is when the answer comes, and removing the row cancels them. A submit waits for all of them, and starts those of the different rows at the same time.

## Prefill and reset a form

Goal: load existing data into a form, and restore it on demand.

```razor
@page "/controlled"
@rendermode InteractiveServer

<KlyFormEngine Form="_form" ShowReset="false" />

<button type="button" @onclick="Prefill" disabled="@_form.IsSubmitting">Use my profile</button>

@code {
    private readonly FormController<Profile> _form = new(Schemas.Profile);

    private void Prefill() => _form.Reset(new Profile { Name = "Alice", Email = "alice@example.com" });
}
```

Pass a `FormController<TModel>` to `KlyFormEngine<TModel>` through `Form` when you need to read or change the form from code. `Reset(model)` clears errors and touched state, returns to the first step, loads the values of the model and makes them the new baseline, so the form is not dirty afterwards. `Reset()` without a model returns to the baseline the controller has now (the values it was built with, or those of the last `Reset(model)` or successful submit). To restore a single field use `ResetField(handle)`, and for a section `ResetSection(key)`; both go back to the baseline too.

## Lay out the fields yourself

Goal: arrange the fields in your own markup, instead of the stacked layout of the form component.

```razor
<CascadingValue Value="_form">
    <div class="grid grid-cols-2 gap-4">
        <KlyFormFieldView Field="@_name" />
        <KlyFormFieldView Field="@_email" />
    </div>
</CascadingValue>

@code {
    private readonly FormController<Profile> _form = new(Schemas.Profile);
    private readonly FormField<Profile, string> _name = Schemas.Profile.Field(m => m.Name);
    private readonly FormField<Profile, string> _email = Schemas.Profile.Field(m => m.Email);
}
```

`KlyFormFieldView` takes the handle the schema gave and draws the field with its label, help and error. Place the controller with a `CascadingValue` (or pass it with `Form`), and Razor infers `TModel` and `TValue` from the handle. It does not subscribe to the controller: render it from a component that re-renders on `Changed` (`KlyFormEngine<TModel>` does) so changes made elsewhere show up.

## Add your own control

Goal: use a control the library does not have, such as a star picker or a map, as a field that is validated, dirty-tracked and written into the model like any other.

In a typed form the control gets the type of the member. Write the control as a component that edits one field through a `FormControlContext<TValue>`, where `TValue` is the type of the member:

```razor
@* StarPicker.razor: a Razor component that edits one int field through its FormControlContext *@
<div id="@Control.Id" role="radiogroup" aria-labelledby="@Control.LabelledBy" aria-describedby="@Control.DescribedBy"
     aria-invalid="@(Control.Error is null ? null : "true")">
    @for (var star = 1; star <= 5; star++)
    {
        var value = star;
        <button type="button" disabled="@Control.Disabled" aria-pressed="@(Control.Current() >= value ? "true" : "false")"
                @onclick="@(() => Control.Commit(value))" @onblur="Control.Blur">★</button>
    }
</div>

@code {
    [Parameter, EditorRequired] public FormControlContext<int> Control { get; set; } = default!;
}
```

`FormControlContext<TValue>` gives it what the built-in controls use: `Id` (put it on the control so the label points at it), `Value` and `Current()`, `Set(value)` while the user edits, `Commit(value)` for a complete change that should show its error at once, `Blur()` when focus leaves, `Error`, `Disabled`, `Required`, `Validating`, and `DescribedBy`, `LabelledBy` and `ErrorId` for the ARIA attributes. `Value` is typed as the member (`0` for an `int` that is empty or holds text that is not a number yet). For a control made of several inputs, put `role="group"` or `radiogroup` on its root and point `aria-labelledby` at `Control.LabelledBy`. The component draws the label, description, help, error and the reset button around your control, so the renderer only draws the control.

To use it in one form, put a `KlyFieldTemplate` inside the form component and name the field with its handle. Its content draws the control from the context, and it replaces the control of any field, a built-in kind as well as a field declared with `AsCustom()`:

```razor
<KlyFormEngine Schema="_schema" Model="_review" OnSave="SaveAsync">
    <KlyFieldTemplate Field="@_rating" Context="rating">
        <StarPicker Control="rating" />
    </KlyFieldTemplate>
    <KlyFieldTemplate Field="@_volume" Context="c">
        <input type="range" min="0" max="11" id="@c.Id" value="@c.Value" aria-describedby="@c.DescribedBy"
               @oninput="@(e => c.Set(int.Parse(e.Value!.ToString()!)))" @onblur="c.Blur" />
    </KlyFieldTemplate>
</KlyFormEngine>

@code {
    private readonly Review _review = new();

    private static readonly FormSchema<Review> _schema = FormSchema.For<Review>(s =>
    {
        s.Field(m => m.Rating, f => f.Range(1, 5).Required().Label("How was it?"));
        s.Field(m => m.Volume, f => f.Range(0, 11));
        s.Field(m => m.Comment);
    });

    private readonly FormField<Review, int> _rating = _schema.Field(m => m.Rating);
    private readonly FormField<Review, int> _volume = _schema.Field(m => m.Volume);

    private Task<bool> SaveAsync(Review review, FormController<Review> form, CancellationToken ct) => Task.FromResult(true);
}
```

The base `FormControlContext` also has the string boundary for a raw HTML input: `Text` is what the input should show (the text the user typed when it is not a value yet) and `SetText(text)` parses it, keeping text that is not a value so the field reports it instead of a zero. A `KlyFieldTemplate` must sit inside `KlyFormEngine<TModel>` or `KlyFormPage<TModel>` (or have its `Form` set), and it does not apply to the columns of a repeatable list.

To register a control for the whole app, declare the field with `AsCustom(key)` and register the renderer by value type:

```csharp
public static readonly FormSchema<Rated> Schema = FormSchema.For<Rated>(s =>
    s.Field(m => m.Rating, f => f.AsCustom("stars").Label("How was it?").Range(1, 5)));
```

```csharp
services.AddKlyrooForm(f => f.CustomField<int>("stars", ctx => builder =>
{
    builder.OpenComponent<StarPicker>(0);
    builder.AddComponentParameter(1, nameof(StarPicker.Control), ctx);
    builder.CloseComponent();
}));
```

A renderer is used only by fields of its value type: a field of another type that names the key shows the "no renderer" notice instead of a control that would read the wrong type. Renderers are kept by key and value type, so typed renderers of several value types, and a runtime-mode renderer, can share one key. A `KlyFieldTemplate` of the field wins over the registered renderer. A column of a repeatable list declared with `AsCustom(key)` uses the registered renderer. Because `FormControlContext<TValue>` is created by the form, you test a control by rendering the form that holds it, as in [Test your forms](#test-your-forms).

## Upload files

Goal: let the user attach files, reject the wrong ones before they reach your server, and read the content when saving.

```csharp
public sealed class Report
{
    public string Title { get; set; } = "";
    public List<FormFileValue> Attachments { get; set; } = [];
}

public static class ReportForm
{
    public static readonly FormSchema<Report> Schema = FormSchema.For<Report>(s =>
    {
        s.Field(m => m.Title, f => f.Required());
        s.Field(m => m.Attachments, f => f
            .Label("Attachments")
            .Accept(".pdf,image/*")
            .MaxFileSize(5 * 1024 * 1024));
    });
}
```

A member of type `FormFileValue?` holds one file, and a `List<FormFileValue>` holds several. A chosen file is read into memory when it is chosen, so the value holds its bytes and does not depend on the browser input, which a step change, a hidden field or a removal unmounts. That makes `MaxFileSize` also the most memory one file can take: it defaults to 10 MiB (`FormFileValue.DefaultMaxSize`) when you leave it unset, each file of a multiple field counts, and the bytes stay for as long as the form holds the value. A file above the limit is not read: it stays in the list so validation can name it, and opening it throws. Set a larger `MaxFileSize` on purpose if you accept larger files, and prefer to upload very large files by another route. A field of several files has no limit on their number or their total size unless you set one: `.MaxFiles(5)` and `.MaxTotalBytes(20 * 1024 * 1024)` are checked on validation, and the components read none of the files of a choice above `MaxFiles` and stop reading once the files add up above `MaxTotalBytes`, so on Blazor Server one user cannot fill the memory of the server with a large selection.

The control is a Blazor `InputFile` behind a button, with the chosen files listed under it and a remove button on each. A `FormFileValue` has the name, size and content type the browser reported, and `OpenReadAsync()` to open the content. It has no UI type in it, so the same field works in a unit test (`FormFileValue.FromBytes("a.pdf", bytes, "application/pdf")`) and in the model you hand to your service:

```csharp
var saved = await form.SubmitAsync(async (report, ct) =>
{
    foreach (var file in report.Attachments)
    {
        await using var stream = await file.OpenReadAsync(ct);
        await storage.UploadAsync(file.Name, stream, ct);
    }
    return true;
});
```

`Accept` is the `accept` attribute of the input, which only filters the picker, so the controller checks it again on validation (`.png` matches the extension, `image/png` the content type, `image/*` a family, ignoring case), together with `MaxFileSize` for each file and the number of files for a field that takes one. The messages name the file and the limit (`report.pdf is larger than 5 MB`) and follow the locale. A rejected file stays in the list so the user sees which one it was, and the form cannot be submitted until it is removed. The size and type come from the browser: they are for the user's benefit, so check them again on the server. `Accept` in particular is not a security check, since a client can send any content under an accepted name and type: inspect the content itself before you store or serve it. Files are not part of drafts, since their content cannot be restored, and `RestoreDraft()` never fills a file field from stored text.

In Blazor Server the content streams over the circuit when you read it, and `InputFile` reads from the browser only then, so opening a file you do not need costs nothing. `OpenReadAsync` can be called several times, and each call returns a new stream.

## Read the rules from data annotations

Goal: reuse the attributes you already put on a model as the rules of the form, and keep the model checks you wrote with `IValidatableObject`.

Install the extra package. It brings `Klyroo.Form.Core`:

```bash
dotnet add package Klyroo.Form.DataAnnotations --prerelease
```

```csharp
public sealed class AnnotatedSignup : IValidatableObject
{
    [Required, StringLength(80), Display(Name = "Full name", Prompt = "Ada Lovelace", Order = 1)]
    public string Name { get; set; } = "";

    [Required, EmailAddress, Display(Order = 2)]
    public string Email { get; set; } = "";

    [Range(18, 120), Display(Order = 3)]
    public int Age { get; set; } = 18;

    public Plan Plan { get; set; } = Plan.Free;

    [DataType(DataType.Date), Display(Name = "Start date")]
    public DateOnly? StartDate { get; set; }

    [Required, DataType(DataType.Password), MinLength(8)]
    public string Password { get; set; } = "";

    [Compare(nameof(Password), ErrorMessage = "The passwords differ")]
    [DataType(DataType.Password), Display(Name = "Confirm password")]
    public string? ConfirmPassword { get; set; }

    public Address Address { get; set; } = new();

    public bool AcceptTerms { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!AcceptTerms)
            yield return new ValidationResult("You must accept the terms", [nameof(AcceptTerms)]);
    }
}

public sealed class Address
{
    public string Street { get; set; } = "";
    public string City { get; set; } = "";
}

public enum Plan { Free, Team, Business }

public static class AnnotatedForm
{
    public static readonly FormSchema<AnnotatedSignup> Schema = FormSchema.For<AnnotatedSignup>(s =>
    {
        s.Title = "Create your account";
        s.Group(m => m.Address, g =>
        {
            g.Field(a => a.Street);
            g.Field(a => a.City);
        });
        s.FromDataAnnotations();
    });
}
```

`FromDataAnnotations()` declares a field for every other member that has a default control and reads the attributes of all of them; `UseDataAnnotations()` only reads the attributes of the fields you declared. The attributes of a field are read by a convention, which runs after the defaults of the member type and before the settings you write in the `Field` call.

Which attribute becomes which rule:

| Attribute | Becomes | Message |
| --- | --- | --- |
| `[Required]` on a string, a number, a date, an enum or a file | `Required` of the engine | Localized, or the `ErrorMessage` you set (fixed when the form is built) |
| `[Required]` on a `bool?`, or with `AllowEmptyStrings = true` | A validator rule that refuses `null` only, as the attribute does (`false` and an empty or blank text are values) | Localized, or the `ErrorMessage` you set |
| `[Required]` on a `bool` or a list | Nothing: a `bool` is never `null` and the form writes an empty list, not `null`, so the attribute always passes. A box that must be checked is `[Range(typeof(bool), "true", "true")]`, a list that needs an item `[MinLength(1)]` | |
| `[StringLength(max)]`, `[MaxLength]` on a string | `MaxLength` of the engine | Localized |
| `[StringLength(max, MinimumLength = n)]`, `n > 0` | `MaxLength` of the engine, and a validator rule that checks both bounds | Localized |
| `[StringLength]` or `[MaxLength]` with an `ErrorMessage` | A validator rule only, with no `MaxLength` on the input | The message of the attribute |
| `[Range(18, 65)]` or `[Range(0.5, 2.5)]` (int or double bounds, inclusive) on a `Number` field | `Min` and `Max` of the engine | Localized |
| `[Range]` with `typeof(decimal)` bounds, an exclusive bound, or on a field that is not a `Number` | A validator rule | Localized for a number; the message of the attribute for a date or another type |
| `[Range]` with an `ErrorMessage` | A validator rule | The message of the attribute |
| `[MinLength]`, `[RegularExpression]`, `[EmailAddress]`, `[Phone]`, `[Url]`, `[CreditCard]` and the other built-in attributes | A validator rule. An empty or blank text passes it (it is `[Required]`'s business), an empty list does not: `[MinLength]`, `[MaxLength]` and `[Length]` count the items of a list | Localized |
| `[Compare]` | A validator rule, and the compared field in `DependsOn` | Localized, with the label of the other field |

Your own `ValidationAttribute`, attributes on the class and `IValidatableObject` run at submit on the model, after the field rules passed, in the order of `Validator.TryValidateObject`: the attributes of the members first, the attributes of the class only when those pass, and `IValidatableObject` only when the class attributes pass too. An attribute of a member gets a `ValidationContext` with the object that holds the member, its `[Display]` name as `DisplayName` and its name as `MemberName`; its error goes to the members its result names, or to its own field when the result names none (as in MVC). The errors of the class and of `IValidatableObject` go to the fields they name, or to the form-level error summary when they name none.

"Localized" is a message of `FormMessages` in the language of the form, in the 12 built-in languages: `[EmailAddress]` says "Enter a valid email address", and `with { InvalidEmail = "..." }` changes it for every form. Give an attribute an `ErrorMessage` or a resource (`ErrorMessageResourceType` and `ErrorMessageResourceName`) and that text is shown instead, always. Do it for `[RegularExpression]`: the built-in message can only say that the value "does not have the expected format". A resource message, and the `[Display]` name in it, are worked out when the rule fails, so a form built once and shared by several cultures shows the message of the culture of the validation (`CultureInfo.CurrentUICulture`). What is fixed when `FormSchema.For` runs is the label, description and placeholder from `[Display]` and the `[Required]` message: build the schema once per culture, or set them yourself, when those must change with the culture. The messages of the form follow the `Messages` of the controller, not the thread culture.

### How the checks compare with Validator

A model validates in the form as it does with `Validator.TryValidateObject`, which ASP.NET Core MVC and the `DataAnnotationsValidator` of Blazor run, on the model the form writes: the same values pass and fail, on the same members. A test suite runs each attribute through both and compares them. The defaults differ from `Validator` in a few places, on purpose:

| Case | `Validator` | The form, by default | With `AttributeMessages` and `ValidateEmptyText` |
| --- | --- | --- | --- |
| Messages | The English message of the attribute, which names the member (`The WorkEmail field is required.`) | The localized message of the form (`FormMessages`), unless the attribute has an `ErrorMessage` or a resource | The message of the attribute, which names the member |
| An empty or blank text, for an attribute other than `[Required]` (`[EmailAddress]` on `""`) | Checked: `""` is not an e-mail address | Passes, as with model binding in ASP.NET Core, which turns it into `null` | Checked |
| `[Range(1, 5)]` on a `double` or a `decimal` | The value is converted to an `int` first, so 5.3 passes | The number itself is compared, so 5.3 fails | As `Validator` |
| `[Compare]` of an empty text with `null` | Different | Equal: both are no text | Different |
| An error of an attribute whose result names no member | Has no member (Blazor shows it in the summary only) | On the field of the member, as in MVC | On the field of the member |
| A member shows | Every failing attribute | The first failing check | The first failing check |
| A nested object (`Address.City`) | Not validated | Validated, as in MVC | Validated |
| A member that is hidden, in a skipped step or not a field of the form | Validated | Not validated: its value is not the user's | Not validated |

And some follow from the model the form writes rather than from the checks: a `string?` gets `null` for an empty input (`f.NullWhenEmpty(false)` keeps the empty text), an empty number input on a member that is not nullable fails `[Required]` (MVC refuses it too, where `Validator` only sees the `0` of the model), and the attributes of a member run in the form before the attributes of the class and `IValidatableObject`, which run at submit once every field is valid.

To get, field by field, what `Validator` gives, with its messages:

```csharp
var schema = FormSchema.For<Signup>(s => s.FromDataAnnotations(o =>
{
    o.AttributeMessages = true;   // the messages and the comparisons of the attributes themselves
    o.ValidateEmptyText = true;   // "" is checked as the model holds it
}));
```

These are the `DataAnnotationsOptions`. `AttributeMessages` also takes the length limit and the bounds off the input (no `maxlength`, `min` or `max`), since the attribute does the check.

### Use a service in an attribute or in IValidatableObject

The `ValidationContext` of your own attributes and of `IValidatableObject` offers the services of the controller, as it offers those of the request in MVC:

```csharp
public sealed class Invitation : IValidatableObject
{
    [Required]
    public string Team { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        // Scoped: the teams of the user who fills in the form.
        var teams = context.GetRequiredService<ICurrentUserTeams>();
        if (!teams.Contains(Team)) yield return new ValidationResult("You are not in this team", [nameof(Team)]);
    }
}
```

There is nothing to set up. `KlyFormEngine`, `KlyFormPage` and `KlyFormFieldView` give the controller they show their own services, those of the circuit in Blazor Server and of the window in .NET MAUI, so one static schema serves every user and each gets their own scoped services. For a form without a component, such as a test or a console app, set them on the controller: `new FormController<Invitation>(schema, model) { Services = provider }`.

## Bind the form to an EditContext

Goal: show the errors of a Klyroo form in Blazor's `ValidationMessage` and `ValidationSummary`, or put an input of another library (an `InputText`, a MudBlazor field) inside the form and have its changes reach the form.

Set `CascadeEditContext` on the component. It creates an `EditContext` for the model, ties the form to it and cascades it to what it renders, including its `ChildContent`:

```razor
<KlyFormEngine Schema="schema" Model="order" OnSave="SaveAsync" CascadeEditContext="true">
    <ValidationSummary />
    <ValidationMessage For="() => order.Address.City" />
    <ValidationMessage For="() => order.Lines[0].Sku" />
    <InputText @bind-Value="order.Reference" />
</KlyFormEngine>
```

- The errors the form shows, as the form shows them (after a field is left or a submit failed, see [Validate a field with custom rules](#validate-a-field-with-custom-rules)), are written to a `ValidationMessageStore` of the edit context. A field is named the way `FieldIdentifier.Create` names its member: `() => order.Address.City` is the member `City` of `order.Address`, and `() => order.Lines[0].Sku` the member `Sku` of the first item of the list. A form-level error (`SetFormError`) goes to the model itself, which `ValidationSummary` lists.
- An input that reports a change with `EditContext.NotifyFieldChanged`, as `InputText` and the inputs of other component libraries do, changes the form: the new value of the model member is read into the form and the field is marked touched, so it validates as if the user had left it. `@bind-Value="order.Reference"` writes the model at once; the form writes the model again, all of it, on submit.
- `EditContext.Validate()` and `ValidateAsync()` validate the whole form, as the submit button does, and return `false` while the form has errors. The rules run once.
- The edit context is told (`OnValidationStateChanged`) only when a message changes, so typing that changes no error renders nothing more.
- A value the form changes is reported with `EditContext.NotifyFieldChanged`, as the inputs of Blazor report theirs: a control of the form (on every change of its value, so on each keystroke in a text field, as the form itself sees it), a row added or removed (the list member), a restored draft or your code (`Set`, `SetValue`). So `EditContext.IsModified()`, `OnFieldChanged` and the `modified` class follow the form, and `MarkAsUnmodified()` holds until the next change. A change an input reports itself (an `InputText` bound to the model or to the controller) is reported once, and the report never reads the model back into the form. A reset of the form, of a field or the load of a new model marks the fields of the form unmodified. A save does not: call `editContext.MarkAsUnmodified()` after it, as with an `EditForm`.
- An asynchronous rule keeps its debounce and cancellation; its message reaches the edit context when the check ends, and only for the value it checked. See [Asynchronous rules and the edit context](#asynchronous-rules-and-the-edit-context).

To use your own edit context, for example the one of an `EditForm` around the component, pass it in `EditContext`. Its `Model` should be the model the form edits, for the fields to be named by their members. `EffectiveEditContext` returns the edit context in use. For a controller you render without the components, tie it yourself and dispose the tie with the page:

```csharp
var editContext = new EditContext(order);
using var tie = FormEditContext.Attach(editContext, controller);
FieldIdentifier city = tie.FieldIdentifierFor("Address.City");
```

Things to know:

- Do not add a `DataAnnotationsValidator`: the rules of the form already run (read them from the attributes with [Klyroo.Form.DataAnnotations](#read-the-rules-from-data-annotations)), and the attributes would be checked twice.
- A field with no member in the model of the edit context, such as a field of a runtime form, a row added in the form (it has no item until the submit), or a key that is not a member, is named by the model of the edit context and its path: `new FieldIdentifier(model, "lines[2].sku")`. In the runtime mode the model of the edit context is the controller.

### Asynchronous rules and the edit context

On .NET 11, `EditContext.ValidateAsync()` waits for the [asynchronous rules](#check-a-value-against-a-service-while-the-user-types) of the form, as a submit of the form does. The submit of an `EditForm` calls it, so `OnValidSubmit` runs only once the service has answered for the values it submits, and code that validates through the edit context waits the same way:

```csharp
// The form shows "This username is taken" and its ValidationMessage too, or the account is saved.
if (await editContext.ValidateAsync())
{
    form.ApplyTo(account);   // the values are in the form, not yet in the model
    await accounts.SaveAsync(account);
}
```

Validating does not write the values into the model: the form holds them, and writes them into the model when it submits (its own submit button, `OnSave`, `SubmitAsync`). Outside that submit, as in the `OnValidSubmit` or `OnSubmit` of an `EditForm`, write them yourself with `ApplyTo(account)` of the `FormController<Account>` (the one you pass in `Form`, or `EffectiveController` of the component), or `CreateModel()` for a new model; without it `account` still holds what it held when the form was loaded. Better still, submit the controller there: `await form.SubmitAsync((account, ct) => accounts.SaveAsync(account, ct), account)` validates with the asynchronous rules, writes the model, runs the model checks and `OnBeforeSubmit`, which a validation does not run, saves, puts the members back if the save fails, and leaves the form clean. In the runtime mode read the values with `BuildOutput()` of the `DynamicFormController`.

- A run that already checks the current value is joined, and an answer already known is reused, so the service is not called twice for one value.
- While a rule checks the value of a field, as the user leaves it or types, the edit context shows the check: `editContext.IsValidationPending(() => account.Username)` is `true`, and the inputs of Blazor get the `pending` class instead of `valid` or `invalid`. A rule that throws then marks the field faulted (`IsValidationFaulted(() => account.Username)`, the `faulted` class) until its value is checked again or has nothing to check, such as an empty value. A check the edit context stops tracking (a `ValidateAsync()` of the whole form supersedes the checks of its fields) goes on in the form, and the validation joins it. Disposing the tie ends what the edit context tracks.
- A rule that throws (the service is unreachable) does not reach your code: the edit context contains it, as it does for any validator, so `ValidateAsync()` returns `false` and `editContext.IsValidationFaulted()` is `true`. A value that changes under its rule each time it runs also faults the validation rather than passing it.
- On .NET 10 the edit context only validates synchronously: an `EditForm` calls `Validate()`, which uses the answers already known and starts, without their debounce, the rules of the fields that have none, so their messages show when the service answers. `Validate()` cannot wait for them and returns `true` meanwhile. Call `await FormEditContext.Find(editContext)!.ValidateAsync()` in `OnSubmit` (or submit the controller, which waits too) before you save.

## Post a form from static server rendering

Goal: let a form work on a page rendered with static server rendering, without a circuit or WebAssembly: the browser posts the form, the server validates it and renders it again with its errors, or saves it.

Give the component a `FormName`, unique on the page, and add the antiforgery middleware to the app (`app.UseAntiforgery()`, which the Blazor Web App template has):

```razor
@page "/orders/new"
@inject NavigationManager Navigation

<KlyFormEngine Schema="schema" Model="order" FormName="new-order" OnSave="SaveAsync" OnSubmit="Done" TModel="Order" />

@code {
    private static readonly FormSchema<Order> schema = OrderForm.Create();
    private readonly Order order = new();

    private async Task<bool> SaveAsync(Order value, FormController<Order> form, CancellationToken cancellationToken)
    {
        await orders.AddAsync(value, cancellationToken);
        return true;
    }

    // Post, redirect, get: once the form is saved, the page moves on.
    private void Done(Order value) => Navigation.NavigateTo($"/orders/{value.Id}");
}
```

When the page renders without interactivity, the form renders with `method="post"`, the form name and an antiforgery token, and its inputs are named after the fields: `kf[Address.City]` for a field, `kf-rows[Lines][0][Sku]` for a cell of a list, `kf-files[Document]` for a file. On the post, a new instance of the page loads the model as on the first request, then the component reads the posted values into the form, puts back the step of a wizard and the open tabs, and runs the button that was pressed:

| Button | On the server |
| :--- | :--- |
| Submit, or Enter in a field on the last step | Validates and submits: `OnSave`, then `OnSubmit`. On failure the page shows the form again with its errors and the error summary, whose entries link to the fields. |
| Next and Back of a wizard, or Enter before the last step | Validates the step and moves on, or moves back. The values of the other steps travel in hidden inputs. |
| Add and remove a row | Changes the list without validating. A row keeps the item of the model it was loaded from, so the members of the item the form does not edit survive. |
| A tab, a button field | Opens the tab, runs `OnClick`. |
| Reset, Cancel | Shows the form as loaded, raises `OnCancel`. |

How the posted text is read:

- Numbers and dates are read in the invariant form a browser posts (`1234.5`, `2026-12-31`), then in the culture of the request (`CultureInfo.CurrentCulture`, set by `UseRequestLocalization`): `1 234,5` and `31/12/2026` in French. A group separator must be in its place, so `1,5` in English is an error, not 15. Text that is no number or no date gets the "Enter a valid value" message (`FormMessages.InvalidValue`) and keeps the form from submitting. The page sends the text back, but a number or date input shows it empty: the browser drops a value of that type it cannot read. A text input keeps it.
- A checkbox or a switch posts a hidden `false` and, when checked, `true`. Radios, ratings, multiple choices and selects post a hidden empty marker first, so a choice the user cleared is read as empty. A value that is not one of the options is an error.
- Tags are one text input, comma separated. A date range posts two dates.
- A file field posts as `multipart/form-data` (the component sets it). The files are read within `MaxFileSize`, `MaxFiles` and `MaxTotalBytes`, as in an interactive form.
- A custom control or a `KlyFieldTemplate` posts its value when its input carries `name="@context.Name"`, as text the kind of the field reads.
- `Enhance="true"` posts with Blazor's enhanced navigation, which updates the page in place.

Without `FormName`, and once a page is interactive (Server, WebAssembly, Auto), the form renders and behaves as before. `FormName` is meant for the forms of static pages: on a page that is prerendered and then becomes interactive, the prerender has no way to know, so it renders the posting form until the page is interactive.

What a posted form does not do, because it needs script:

- Errors show after a post, not while typing; asynchronous rules run on the server when the form is submitted.
- The clear button of a field, the show and hide button of a password, the reset link of a field or a section, the remove button of one file and the input that creates an option are left out. Clear an input by hand.
- A password and a one-time code are never written into the page: after a failed post the user types them again. Put them on the last step of a wizard.
- A file cannot be written back into a page either: after a failed post the user chooses the file again. A file column in a list is not posted.
- A value of a custom field that is not text, a number, a date or a list of text cannot travel in a hidden input: on another step it keeps the value the form was loaded with.
- Focus does not move to the first error; the error summary links to the fields instead.
- The posted form is data from the browser. The form validates it on submit and never writes a field disabled with `Disabled()`, but check on the server what a user must not change, as you would for any form.

## Drive a form whose type you do not know

Goal: read, fill in or submit any form from code that is not written for one model, such as an assistant, a browser extension, an import or a debugging panel.

Both controllers are an `IFormRuntime`, which lists its fields as `IFormFieldAccess`. A field is read and written as JSON, under the rules a person is held to:

```csharp
public static class FormFiller
{
    /// <summary>Fills in the fields it can, and returns why the others were refused.</summary>
    public static IReadOnlyList<string> Fill(IFormRuntime form, JsonElement values)
    {
        var refused = new List<string>();
        foreach (var field in form.Fields)
        {
            if (field.IsHidden || field.IsDisabled || field.Sensitive) continue;
            if (!values.TryGetProperty(field.Key, out var value)) continue;

            FormWriteResult result = field.TrySet(value);
            if (!result.Ok) refused.Add($"{field.Label}: {result.Error}");
        }
        return refused;
    }
}
```

`SubmitAsync()`, `NextStepAsync()` and `PreviousStepAsync()` return `false` when the form refuses. `GetErrorEntries()` then lists what to correct, as `FormErrorEntry` records with the key of the field and the message a person sees:

```csharp
if (!await form.SubmitAsync())
{
    foreach (var error in form.GetErrorEntries()) Console.WriteLine($"{error.FieldKey}: {error.Message}");
}
```

- `TrySet` checks the value before it stores it. A choice is matched by its value or its label, a date is read as `yyyy-MM-dd`, and a refused value changes nothing. The `FormWriteResult` says why in `Error`.
- `WriteValue(writer)` writes the current value as JSON. A password or a one-time code (`Sensitive`) writes `null`.
- `Error` is the message to show for the field, `IsDirty` whether its value differs from the baseline, and `IsValidating` whether an asynchronous rule is checking it.
- `Options` lists the choices of a field as text, `IsRequired` whether it must have a value now, and `IsOffPage` whether it belongs to another step of a wizard.
- `form.SubmitAsync()`, `NextStepAsync()`, `PreviousStepAsync()` and `Reset()` act on the form. A submit runs the rules and the hooks, not the `OnSave` of the component that shows it.

A repeatable list is an `IFormListFieldAccess`. It adds, removes and moves rows, and `GetCells(row)` returns the cells of a row as `IFormFieldAccess`, named by their column:

```csharp
/// <summary>Adds a row per element of a JSON array of objects, and returns why some cells were refused.</summary>
public static IReadOnlyList<string> Import(IFormRuntime form, string listKey, JsonElement rows)
{
    var refused = new List<string>();
    if (form.Fields.FirstOrDefault(f => f.Key == listKey) is not IFormListFieldAccess { IsHidden: false, IsDisabled: false } list) return refused;
    foreach (var values in rows.EnumerateArray())
    {
        list.AddRow();
        var row = list.RowCount - 1;
        foreach (var cell in list.GetCells(row))
        {
            if (cell.IsDisabled || !values.TryGetProperty(cell.Key, out var value)) continue;
            var result = cell.TrySet(value);
            if (!result.Ok) refused.Add($"Row {row + 1}, {cell.Label}: {result.Error}");
        }
    }
    return refused;
}
```

A cell answers for its row: `IsHidden`, `IsRequired`, `IsDisabled` and `Options` follow the conditions of the column for that row, and the cell stays with the row when `MoveRow` or `RemoveRow` changes its position. The cells of a row added since the baseline are all dirty.

[Klyroo.Agent](https://github.com/Klyroo/klyroo-agent) builds its form tools on this interface.

## Test your forms

Goal: test form logic without a browser, and the rendering with bUnit.

Because `FormController<TModel>` has no UI dependency, most tests are plain xUnit tests. Keep each schema in a factory method that takes its dependencies as arguments, so a page and its tests build the same form:

```csharp
public static class RegisterForm
{
    public static FormSchema<Registration> Create(Func<string, Task<bool>> isEmailTaken) => FormSchema.For<Registration>(s =>
    {
        s.FormKey = "register";
        var email = s.Field(m => m.Email, f => f.Required());
        s.OnBeforeSubmit(async (registration, form) =>
        {
            if (await isEmailTaken(registration.Email))
            {
                form.SetError(email, "This email is already registered");
                return false;
            }
            return true;
        });
    });
}
```

Then drive the controller directly:

```csharp
public sealed class RegisterFormTests
{
    [Fact]
    public async Task A_taken_email_cancels_the_submit_and_shows_an_error()
    {
        var schema = RegisterForm.Create(_ => Task.FromResult(true));
        var form = new FormController<Registration>(schema);
        form.Set(schema.Field(m => m.Email), "alice@example.com");

        Assert.False(await form.SubmitAsync());
        Assert.Equal("This email is already registered", form.GetError(schema.Field(m => m.Email)));
        Assert.True(form.IsDirty);
    }

    [Fact]
    public async Task A_free_email_submits_and_leaves_the_form_clean()
    {
        var schema = RegisterForm.Create(_ => Task.FromResult(false));
        var form = new FormController<Registration>(schema);
        form.Set(schema.Field(m => m.Email), "alice@example.com");

        Registration? saved = null;
        Assert.True(await form.SubmitAsync((registration, ct) =>
        {
            saved = registration;
            return Task.FromResult(true);
        }));
        Assert.False(form.IsDirty);
        Assert.Equal("alice@example.com", saved?.Email);
    }
}
```

To test rendering, add `xunit.v3` and `bunit` (version 2 or later, which uses `BunitContext`) to a test project that references `Klyroo.Form`. Register the services in the constructor, render the components and query the `data-slot` attributes they expose, such as `form-field-error` and `form-title`, instead of CSS classes:

```csharp
public sealed class RegisterFormRenderingTests : BunitContext
{
    public RegisterFormRenderingTests()
    {
        Services.AddKlyrooForm();
    }

    [Fact]
    public void Submitting_an_empty_form_shows_the_required_error()
    {
        var cut = Render<KlyFormEngine<Registration>>(parameters => parameters
            .Add(p => p.Schema, RegisterForm.Create(_ => Task.FromResult(false))));

        cut.Find("form").Submit();

        Assert.Equal("This field is required", cut.Find("[data-slot=form-field-error]").TextContent);
    }

    [Fact]
    public async Task The_overlay_task_completes_with_the_submitted_model()
    {
        var provider = Render<KlyFormProvider>();
        var forms = Services.GetRequiredService<FormService>();

        var pending = forms.CreateFormAsync(
            RegisterForm.Create(_ => Task.FromResult(false)),
            new Registration { Email = "alice@example.com" });
        provider.Render();

        provider.Find("form").Submit();
        var outcome = await pending;

        Assert.True(outcome.IsCompleted);
        Assert.Equal("alice@example.com", outcome.Model?.Email);
    }
}
```

Submitting the `form` element runs the same path as the submit button. The overlay test completes because submitting the form in the provider resolves the task returned by `CreateFormAsync`. To test a field the way a user edits it, find its wrapper with `[data-form-field=Email]` and call `Input(...)` and `Blur()` on the control inside.

## Things to know when binding a model

- **How the key and the kind are chosen.** The key of a field is the member name, and the names of the members down to it joined with dots for a nested one (`Address.City`). The kind comes from the member type: text for a string, `Number` for numbers (an integer must be whole and inside the range of its type, and a `decimal` or `float` inside its own), `Checkbox` for a `bool`, `Select` with the members as options for an enum, `Date`, `DateTime` and `Time` for the date and time types, text for a `Guid`, `Tag` for a list of strings, `DateRange` for a `FormDateRange` and `File` for a `FormFileValue` or a list of them. `[DataType]` can pick `Password`, `Textarea`, `PhoneNumber`, `Date` or `DateTime` instead.
- **Settings written in code win.** Defaults come first, conventions such as data annotations second and the `Field(...)` call last, so `s.Field(o => o.Plan, f => f.AsRadio().Label("Your plan"))` overrides both.
- **Groups, lists and multiple choice.** `s.Group(o => o.Address, g => ...)` lays out the fields of an object member and creates the object when a value is written. `s.List(o => o.Lines, row => ...)` edits a collection member as repeatable rows: the member may be a `List<T>`, an array, `IList<T>`, `ICollection<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` or `IEnumerable<T>`, and the item type needs a parameterless constructor or an `itemFactory`. `controller.Rows(lines)` gives rows whose `Get(column)` reads a cell as its type, and `AddRow` and `RemoveRow` change the list. A row remembers the item it was loaded from: `ApplyTo(model)` writes the edited columns into that same item, so members that are not columns (an `Id`, a concurrency token) survive, creates a new item only for an added row, drops the items of removed rows, keeps the order and does not touch the collection when no row was added, removed or replaced. The collection is changed in place when it can be (a `List<T>`, a `Collection<T>`), through the setter for an array or a read-only list. Only an item the target holds now is written into, so `ApplyTo(other)` and `CreateModel()` create new items and never change the rows of the model the form was loaded from. After a successful `SubmitAsync(save, target)` the rows stand for the items the target now holds, so a form that stays open keeps what `save` set on them. A draft restored with `RestoreDraft` has rows that came from no item, so they are written as new items. `s.MultiSelect(o => o.Roles, options)` holds several chosen values as `FormOption<TElement>`. A chain such as `o => o.Address.City` is accepted for a field and is written only when `Group` declared the object on the way; a list or a multiple choice must be a direct member, so `s.List(o => o.Address.Lines, ...)` is refused when the schema is built, and the message points to `s.Group(o => o.Address, g => g.List(a => a.Lines, ...))`. A collection member with no setter (`public List<Line> Lines { get; } = new();`) is filled in place; one whose type cannot be changed in place (an array, `IReadOnlyList<T>`, `IEnumerable<T>`) is refused when the schema is built, and a collection that is read-only at run time (`new List<T>().AsReadOnly()`) makes `ApplyTo` throw before it changes anything.
- **Fields that are not in the model.** `s.Field<bool>("terms", f => f.Required())` declares a field the form has and the model does not, such as the acceptance of terms. It is read and written through its handle, validated and part of the draft, and never reaches the model.
- **Steps, sections and layout.** `s.Step("account", "Account", st => ..., skipWhen: c => ...)` and `s.Section("billing", "Billing", sec => ..., optional: true)` declare the blocks, and `Card`, `Tabs`, `Heading`, `Info`, `Divider` and `Button` lay a form out. Each returns a handle a field can depend on.
- **Hidden fields.** A field that `VisibleWhen` hides, or that sits in a skipped step, is not written: its member keeps the value it had.
- **Empty values.** An empty input gives `null` for a nullable member and for a nullable string (`string?`), an empty string for a string that is not nullable, and `default` for another value type. A value that is there but is not a value of the member type (text for a number, `9223372036854775808` for a `long`, `abc` in a date restored from a draft, free text written by a custom control) is never turned into `default`: validation reports it as an error on the field (`FormMessages.InvalidValue`, or the more specific number and identifier messages), whatever the validation mode, so `Validate` and `SubmitAsync` fail without throwing, and `ApplyTo` and `CreateModel` called directly throw an `InvalidOperationException` for it. Numbers, enums and dates are converted with the invariant culture whatever the culture of the thread, so a `decimal` round-trips under `fr-FR`.
- **Nullable strings under trimming.** Whether a string member is nullable comes from its nullable annotation, which is read at run time. A trimmed app can turn that metadata off (`System.Reflection.NullabilityInfoContext.IsSupported`, the `NullabilityInfoContextSupport` property of the project): the annotation is then unknown, and every string member gets an empty string for an empty input, because an empty string is valid for any string and a `null` is not. Say it per field with `f.NullWhenEmpty()` (`null`) or `f.NullWhenEmpty(false)` (empty string), which wins over the annotation.
- **Exact numbers.** The `Number` control stores a `double` when the number has up to 15 digits, which is what a user types, and a `decimal` when its digits would not fit, so `long.MaxValue`, `ulong.MaxValue`, a `decimal` of 28 digits and a `double` of 17 digits round-trip exactly, and an input shows every digit (a `float` shows `0.1`, not `0.10000000149011612`). `Range` bounds are stored as doubles, but a value is compared with them digit for digit, both when it is written (`TrySet`, an agent) and when the form is validated: a `decimal` of `100.0000000000000001` is above a `Range(0m, 100m)`, and a `long` of `9007199254740993` is above a maximum of `2^53`. A double cannot tell `long.MaxValue` from the next integer, so every integer member also gets exact rules for being whole and inside its type, and `decimal` and `float` members one for fitting their type, with `FormMessages.WholeNumber` and `FormMessages.NumberOutOfRange`.
- **Dates and times.** The control shows a `DateTime` to the millisecond, which is all a browser `datetime-local` input accepts. A `DateTime`, `DateTimeOffset`, `TimeOnly` or enum member that the user did not change keeps its value as it is when you write into the same model, with its ticks, its `DateTimeKind` and, for an enum, a number that no member has (`(Status)42`). A value the user typed takes the `DateTimeKind` of the value it replaces, and is `Unspecified` when there was none. A `DateTimeOffset` keeps the offset of the value it replaces, and a default one has offset zero (the text is read as UTC).
- **A write is all or nothing.** `ApplyTo` converts every value and checks every object on the way to a member (creating the ones declared with `Group`) before it sets the first member, so an error leaves the model as it was. If a setter of your model throws, the members already set are put back. With a `target`, `SubmitAsync` also puts the members back when a check, a hook or your save step fails or throws, so the model holds only what was saved. Only the members the form wrote are put back: what a hook or your save step changes itself, on the model or elsewhere, is its own business, and a setter that refuses to take its old value back is skipped.
- **A record without a parameterless constructor.** Tell the builder how to create one with `s.Factory(() => new Point(0, 0))`. The model is created for `CreateModel`, for the model checks and for a new controller without a model, which starts from the values of that empty model, so property initializers are the defaults of the form (a `Default(...)` on a field wins over them). A form with model checks (`Validate`, `UseDataAnnotations`, `FromDataAnnotations`) and no way to create the model throws an `InvalidOperationException` from `FormSchema.For`, instead of failing at every submit.
- **Not supported.** Flags enums, a struct as the model (`FormSchema.For<TModel>` requires a class: the form writes into the object it is given, and a struct would be copied on the way), members of struct type nested in the model, fields (only properties are bound), a collection that is not one of the shapes above (`HashSet<T>`), and attributes on an enum member (`[Display]` on the members of an enum: pass `Options` instead).

The schema does not compile expressions: `o => o.Address.City` is only read to find the members. Values are read and written through delegates created from the property accessors, and by reflection for a chain, an interface member or a collection. The model type is annotated so its public properties and constructor are kept when an app is trimmed. `Klyroo.Form.Core` is trim and AOT analyzer clean; `Klyroo.Form.DataAnnotations` is trim-correct and not declared AOT compatible, see [Platforms](platforms.md#nativeaot-and-trimming).

