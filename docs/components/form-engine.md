# FormEngine

Renders a form declared from a C# model with FormSchema.For&lt;TModel>: fields, rules, conditions, repeatable rows and steps, with a header, a stepper and the footer actions. A schema is stateless and kept in a static field, because a new schema instance makes the component start a new controller and drop what was typed.

## Examples

### Form from a C# model

Razor infers TModel from Schema and Model, but a method group given to OnSubmit stops the inference, so the example writes TModel. OnSave runs after validation while the form shows its saving state and returns true when the save worked; OnSubmit is raised afterwards with the same model. A submit writes the values into Model all or nothing. Statically rendered the form appears but does not react to input.

```razor demo="FormEngineExample"
<div class="flex w-full max-w-lg flex-col gap-4">
    <KlyFormEngine TModel="Contact" Schema="Schema" Model="_contact" SubmitLabel="Send" OnSave="SaveAsync" OnSubmit="Sent" />
    @if (_sentTo is not null)
    {
        <p class="m-0 text-sm text-(--klyroo-text-muted)">Thanks, we will write to @_sentTo.</p>
    }
</div>

@code {
    private readonly Contact _contact = new();
    private string? _sentTo;

    // A static field: a new schema instance makes the component start a new controller and drop what was typed.
    private static readonly FormSchema<Contact> Schema = FormSchema.For<Contact>(s =>
    {
        s.FormKey = "contact";
        s.Title = "Contact us";
        s.Field(c => c.Name, f => f.Label("Your name").Required());
        s.Field(c => c.Email, f => f.Label("Email").Required().Rule(e => e.Contains('@'), "Enter a valid email address"));
        s.Field(c => c.Topic, f => f.AsRadio());
        s.Field(c => c.Message, f => f.AsTextarea().Required().MaxLength(500));
    });

    // Runs after validation, while the form shows its saving state. Return false to keep the edits and the form open.
    private Task<bool> SaveAsync(Contact contact, FormController<Contact> form, CancellationToken cancellationToken) => Task.FromResult(true);

    private void Sent(Contact contact) => _sentTo = contact.Email;

    public enum Topic { Sales, Support, Press }

    public sealed class Contact
    {
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public Topic Topic { get; set; }
        public string Message { get; set; } = "";
    }
}
```

### Conditions and repeatable rows

VisibleWhen shows the gift message only while the switch is on, and the handle of the switch is captured in a local. List declares the rows, and Required on the list asks for at least one.

```razor demo="FormEngineConditionsExample"
<div class="w-full max-w-2xl">
    <KlyFormEngine Schema="Schema" Model="_order" SubmitLabel="Place order" />
</div>

@code {
    private readonly Order _order = new();

    private static readonly FormSchema<Order> Schema = FormSchema.For<Order>(s =>
    {
        s.FormKey = "order";
        s.Title = "New order";
        s.Field(m => m.Customer, f => f.Label("Customer").Required());
        var gift = s.Field(m => m.Gift, f => f.Label("This is a gift").AsSwitch());
        // Shown only while the switch is on, and left out of the validation while hidden.
        s.Field(m => m.GiftMessage, f => f.Label("Gift message").AsTextarea().VisibleWhen(c => c.Get(gift)).DependsOn(gift));
        s.List(m => m.Lines, row =>
        {
            row.Field(l => l.Sku, f => f.Label("SKU").Required().MaxLength(12));
            row.Field(l => l.Qty, f => f.Label("Quantity").Range(1, 99));
            row.Field(l => l.Price, f => f.Label("Unit price").Rule(p => p > 0, "The price must be above zero"));
        }, addLabel: "Add line", configure: f => f.Required());
    });

    public sealed class Order
    {
        public string Customer { get; set; } = "";
        public bool Gift { get; set; }
        public string GiftMessage { get; set; } = "";
        public List<OrderLine> Lines { get; set; } = [];
    }

    public sealed class OrderLine
    {
        public string Sku { get; set; } = "";
        public int Qty { get; set; } = 1;
        public decimal Price { get; set; }
    }
}
```

### Computed fields

Computed works the amount of each line and the total out after every change, before any rule runs, so the rule on the total always reads the right one. The input is read-only: the user can select and copy the value, and nothing else can write it. SubmitLabel in the schema names the button.

```razor demo="FormEngineComputedExample"
<div class="w-full max-w-2xl" data-testid="form-computed">
    <KlyFormEngine Schema="Schema" Model="_invoice" />
</div>

@code {
    private readonly Invoice _invoice = new() { Lines = [new() { Item = "Desk", Quantity = 2, Price = 150m }, new() { Item = "Lamp", Price = 40m }] };

    private static readonly FormSchema<Invoice> Schema = FormSchema.For<Invoice>(s =>
    {
        s.FormKey = "invoice";
        s.Title = "New invoice";
        s.SubmitLabel = "Send invoice";
        FormField<InvoiceLine, decimal> amount = null!;
        var lines = s.List(m => m.Lines, row =>
        {
            row.Field(l => l.Item, f => f.Required());
            var quantity = row.Field(l => l.Quantity, f => f.Range(1, 99));
            var price = row.Field(l => l.Price);
            amount = row.Field(l => l.Amount, f => f.Computed((line, form) => line.Get(quantity) * line.Get(price)));
        }, addLabel: "Add line");
        var shipping = s.Field(m => m.Shipping);
        s.Field(m => m.Total, f => f
            .Computed(form => form.Rows(lines).Sum(line => line.Get(amount)) + form.Get(shipping))
            .Rule(total => total <= 1000m, "Ask a manager to approve more than 1,000"));
    });

    public sealed class Invoice
    {
        public List<InvoiceLine> Lines { get; set; } = [];
        public decimal Shipping { get; set; } = 10m;
        public decimal Total { get; set; }
    }

    public sealed class InvoiceLine
    {
        public string Item { get; set; } = "";
        public int Quantity { get; set; } = 1;
        public decimal Price { get; set; }
        public decimal Amount { get; set; }
    }
}
```

### Options loaded from a server

OptionsAsync loads the cities when the field is shown and again when the country changes, which DependsOn says. Meanwhile the field says that it loads; a city the new country does not have is emptied, and a country chosen before is not asked for again. Choose the last country to see a failed load and its button to try again.

```razor demo="FormEngineLoadedOptionsExample"
<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-loaded-options">
    <KlyFormEngine TModel="Trip" Form="_form" Model="_trip" OnSubmit="Booked" />
    @if (_booked is not null)
    {
        <p class="m-0 text-sm text-(--klyroo-text-muted)" data-testid="form-loaded-options-result">@_booked</p>
    }
</div>

@code {
    private readonly Trip _trip = new() { Country = "FR", City = "lyon" };
    private readonly FormController<Trip> _form;
    private string? _booked;

    public FormEngineLoadedOptionsExample() => _form = new(Schema, _trip);

    private static readonly FormSchema<Trip> Schema = FormSchema.For<Trip>(s =>
    {
        s.FormKey = "trip";
        s.SubmitLabel = "Book";
        var country = s.Field(m => m.Country, f => f.Options([new("FR", "France"), new("IT", "Italy"), new("XX", "A country whose server is down")]));
        // Loads when the field is shown, and again when the country changes. France is asked for once: its cities are kept.
        s.Field(m => m.City, f => f
            .Required()
            .OptionsAsync((form, ct) => LoadCitiesAsync(form.Get(country), ct))
            .DependsOn(country));
    });

    // Stands for your API.
    private static async ValueTask<IReadOnlyList<FormOption<string>>> LoadCitiesAsync(string? country, CancellationToken cancellationToken)
    {
        await Task.Delay(700, cancellationToken);
        return country switch
        {
            "FR" => [new("paris", "Paris"), new("lyon", "Lyon"), new("lille", "Lille")],
            "IT" => [new("rome", "Rome"), new("milan", "Milan"), new("turin", "Turin")],
            _ => throw new HttpRequestException("The service did not answer."),
        };
    }

    private void Booked(Trip trip) => _booked = $"Booked: {trip.City}, {trip.Country}";

    public sealed class Trip
    {
        public string Country { get; set; } = "";
        public string City { get; set; } = "";
    }
}
```

### Check the model with a service

Validate checks the model as a whole on submit. An IFormValidator is the same for code that waits, such as a question to your server, and runs only when the other checks found nothing. ValidateWith&lt;TValidator>() takes it from the services of the user, and the guides show the one that runs FluentValidation.

```razor demo="FormEngineModelCheckExample"
<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-model-check">
    <KlyFormEngine TModel="Booking" Schema="Schema" Model="_booking" OnSubmit="Booked" />
    @if (_booked is not null)
    {
        <p class="m-0 text-sm text-(--klyroo-text-muted)">@_booked</p>
    }
</div>

@code {
    private readonly Booking _booking = new() { Rooms = 5 };
    private string? _booked;

    private static readonly FormSchema<Booking> Schema = FormSchema.For<Booking>(s =>
    {
        s.FormKey = "booking";
        s.SubmitLabel = "Book";
        s.Field(m => m.Guests, f => f.Range(1, 20));
        s.Field(m => m.Rooms, f => f.Range(1, 20).Help("Three rooms are free"));
        s.Validate((booking, errors) =>
        {
            if (booking.Rooms > booking.Guests) errors.Add(m => m.Rooms, "There are more rooms than guests");
        });
        // Asked only once everything else is right. In an app: s.ValidateWith<RoomValidator>(), with your services in its constructor.
        s.ValidateWith(new RoomValidator());
    });

    private void Booked(Booking booking) => _booked = $"{booking.Rooms} rooms booked.";

    private sealed class RoomValidator : IFormValidator<Booking>
    {
        public async ValueTask ValidateAsync(Booking model, FormModelErrors<Booking> errors, CancellationToken cancellationToken)
        {
            await Task.Delay(400, cancellationToken);
            if (model.Rooms > 3) errors.Add(m => m.Rooms, "Only three rooms are free");
        }
    }

    public sealed class Booking
    {
        public int Guests { get; set; } = 4;
        public int Rooms { get; set; } = 1;
    }
}
```

### Steps

Each step declares its fields and the controller validates only the current step when the user presses Next. A step with skipWhen is passed over in both directions, so a field in it can be Required without asking users who never see it.

```razor demo="FormEngineStepsExample"
<div class="w-full max-w-lg">
    <KlyFormEngine TModel="Signup" Schema="Schema" SubmitLabel="Create account" OnSubmit="Created" />
    @if (_created is not null)
    {
        <p class="m-0 mt-3 text-sm text-(--klyroo-text-muted)">Account created for @_created.</p>
    }
</div>

@code {
    private string? _created;

    private void Created(Signup signup) => _created = signup.Email;

    private static readonly FormSchema<Signup> Schema = Build();

    private static FormSchema<Signup> Build()
    {
        FormField<Signup, PlanTier> plan = null!;
        return FormSchema.For<Signup>(s =>
        {
            s.FormKey = "signup";
            s.Title = "Create your account";
            s.Step("account", "Account", step =>
            {
                step.Field(m => m.Email, f => f.Label("Email").Required().Rule(v => v.Contains('@'), "Enter a valid email address"));
                step.Field(m => m.Password, f => f.AsPassword().Required().Rule(v => v.Length >= 8, "Use at least 8 characters"));
            });
            s.Step("plan", "Plan", step => plan = step.Field(m => m.Plan, f => f.AsRadio()));
            // Passed over, in both directions, while the Free plan is chosen: its field is not required of that user.
            s.Step("billing", "Billing", step =>
            {
                step.Field(m => m.VatNumber, f => f.Label("VAT number").Required());
            }, skipWhen: c => c.Get(plan) == PlanTier.Free);
        });
    }

    public enum PlanTier { Free, Team }

    public sealed class Signup
    {
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public PlanTier Plan { get; set; }
        public string VatNumber { get; set; } = "";
    }
}
```

### Controller

With Form the controller is yours: the page reads IsDirty and HasBlockingErrors from it and re-renders on its Changed event. Model is then only the target of a submit.

```razor demo="FormEngineControllerExample"
@implements IDisposable

<div class="flex w-full max-w-lg flex-col gap-4">
    <KlyFormEngine TModel="Profile" Form="_form" Model="_profile" SubmitLabel="Save" ShowReset="false" />
    <p class="m-0 text-sm text-(--klyroo-text-muted)">
        Changed: @(_form.IsDirty ? "yes" : "no") · Blocking errors: @(_form.HasBlockingErrors ? "yes" : "no")
    </p>
</div>

@code {
    private readonly Profile _profile = new() { Name = "Ada Lovelace", Email = "ada@example.com" };
    private FormController<Profile> _form = default!;

    private static readonly FormSchema<Profile> Schema = FormSchema.For<Profile>(s =>
    {
        s.FormKey = "profile";
        s.Title = "Your profile";
        s.Field(m => m.Name, f => f.Required());
        s.Field(m => m.Email, f => f.Required().Rule(v => v.Contains('@'), "Enter a valid email address"));
    });

    protected override void OnInitialized()
    {
        // With Form the controller is yours: read it from code, and re-render when it changes.
        _form = new FormController<Profile>(Schema, _profile);
        _form.Changed += OnChanged;
    }

    private void OnChanged() => InvokeAsync(StateHasChanged);

    public void Dispose() => _form.Changed -= OnChanged;

    public sealed class Profile
    {
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
    }
}
```

### Post from static rendering

With FormName, a form on a page rendered without interactivity posts to the page: method="post", the form name, an antiforgery token and inputs named after the fields (kf[Customer]). The server reads the post back into the form and validates it: an invalid post renders the form again with its errors and an error summary that links to the fields, a valid one runs OnSave, then OnSubmit, which redirects here (post, redirect, get), so a reload does not post again. Numbers are read in the invariant form, then in the culture of the request: 1 234,5 in French. The example is static on the ssr page of this site; in an interactive render mode the form works as before.

```razor demo="FormEngineStaticPostExample"
@inject NavigationManager Navigation

<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-static-post">
    @if (_saved is not null)
    {
        <p class="m-0 rounded-lg border border-(--klyroo-border) bg-(--klyroo-bg-muted) px-3 py-2 text-sm" role="status" data-testid="form-static-post-saved">@_saved</p>
    }
    @* FormName makes the statically rendered form post to this page: method="post", an antiforgery token and inputs named after the fields. *@
    <KlyFormEngine TModel="Order" Schema="Schema" Model="_order" FormName="static-order" SubmitLabel="Place order" OnSave="SaveAsync" OnSubmit="Placed" />
</div>

@code {
    private readonly Order _order = new();
    private string? _saved;

    // A static field: a new schema instance makes the component start a new controller and drop what was typed.
    private static readonly FormSchema<Order> Schema = FormSchema.For<Order>(s =>
    {
        s.FormKey = "static-order";
        s.Title = "New order";
        s.Field(o => o.Customer, f => f.Label("Customer").Required());
        s.Field(o => o.Amount, f => f.Label("Amount").Required().Range(1, 1_000_000));
    });

    // After the redirect: the address says what was saved.
    protected override void OnInitialized()
    {
        var query = new Uri(Navigation.Uri).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        if (query.TryGetValue("customer", out var customer) && query.TryGetValue("amount", out var amount))
        {
            _saved = $"Saved the order of {customer} for {amount}.";
        }
    }

    // Runs on the server after the post validated. A real page writes the order to its database here.
    private Task<bool> SaveAsync(Order order, FormController<Order> form, CancellationToken cancellationToken) => Task.FromResult(true);

    // Post, redirect, get: once saved, the page moves on, so a reload does not post the order again.
    private void Placed(Order order)
    {
        var path = new Uri(Navigation.Uri).AbsolutePath;
        Navigation.NavigateTo($"{path}?customer={Uri.EscapeDataString(order.Customer)}&amount={order.Amount?.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    public sealed class Order
    {
        public string Customer { get; set; } = "";
        public decimal? Amount { get; set; }
    }
}
```

### Enhanced post

Enhance posts with the enhanced navigation of Blazor: the response is merged into the page instead of loading a new one, so the scroll position and the rest of the page stay. Without a redirect, OnSubmit sets the outcome and the page renders it.

```razor demo="FormEngineEnhancedPostExample"
<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-enhanced-post">
    @* Enhance posts with the enhanced navigation of Blazor: the page is updated in place instead of loaded again. *@
    <KlyFormEngine TModel="Subscription" Schema="Schema" Model="_subscription" FormName="enhanced-subscription" Enhance="true" SubmitLabel="Subscribe" OnSubmit="Subscribed" />
    @if (_subscribed is not null)
    {
        <p class="m-0 text-sm text-(--klyroo-text-muted)" role="status" data-testid="form-enhanced-post-done">Subscribed @_subscribed.</p>
    }
</div>

@code {
    private readonly Subscription _subscription = new();
    private string? _subscribed;

    private static readonly FormSchema<Subscription> Schema = FormSchema.For<Subscription>(s =>
    {
        s.FormKey = "enhanced-subscription";
        s.Title = "Newsletter";
        s.Field(m => m.Email, f => f.Label("Email").Required().Rule(e => e.Contains('@'), "Enter a valid email address"));
    });

    // Without a redirect, the page renders again with the outcome, and the enhanced navigation merges it into the page.
    private void Subscribed(Subscription subscription) => _subscribed = subscription.Email;

    public sealed class Subscription
    {
        public string Email { get; set; } = "";
    }
}
```

### EditContext and ValidationMessage

CascadeEditContext creates an EditContext for the model, ties the form to it and cascades it to the content of the component, so ValidationMessage and ValidationSummary show the errors of the form, after a post as well. Do not add a DataAnnotationsValidator: the rules of the form already run.

```razor demo="FormEngineEditContextExample"
<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-edit-context">
    @* CascadeEditContext ties the form to a Blazor EditContext: ValidationMessage and ValidationSummary show the errors of the form. *@
    <KlyFormEngine TModel="Shipment" Schema="Schema" Model="_shipment" FormName="edit-context-shipment" CascadeEditContext="true" SubmitLabel="Ship">
        <div class="text-sm text-(--klyroo-error-text)" data-testid="form-edit-context-message">
            <ValidationMessage For="() => _shipment.City" />
        </div>
    </KlyFormEngine>
</div>

@code {
    private readonly Shipment _shipment = new();

    private static readonly FormSchema<Shipment> Schema = FormSchema.For<Shipment>(s =>
    {
        s.FormKey = "edit-context-shipment";
        s.Title = "Shipment";
        s.Field(m => m.City, f => f.Label("City").Required());
    });

    public sealed class Shipment
    {
        public string City { get; set; } = "";
    }
}
```

### EditForm, an async rule and IsModified

FormEditContext.Attach ties a controller to the EditContext of an EditForm around fields placed with KlyFormFieldView. The submit of the EditForm calls ValidateAsync of the edit context, which waits for the asynchronous rules of the form: OnValidSubmit runs only once the service has answered for the submitted value, and for ada or admin OnInvalidSubmit runs instead and ValidationMessage and ValidationSummary show the answer. The EditForm validates the form without submitting the controller, so OnValidSubmit writes the values into the model with ApplyTo before saving it. While the rule runs, IsValidationPending is true and the inputs of Blazor get the pending class. The form reports its changes with NotifyFieldChanged, so IsModified and the modified class follow the typing. The rule needs an interactive render mode.

```razor demo="FormEditFormAsyncExample"
@implements IDisposable

@* An EditForm of Blazor around the fields of a Klyroo form: FormEditContext.Attach ties the controller to the EditContext of the EditForm. *@
<div class="flex w-full max-w-lg flex-col gap-4" data-testid="form-edit-form-async">
    <EditForm EditContext="_editContext" OnValidSubmit="Created" OnInvalidSubmit="Refused">
        <CascadingValue Value="_form">
            <div class="flex flex-col gap-3">
                <KlyFormFieldView Field="_username" />
                <div class="text-sm text-(--klyroo-error-text)" data-testid="form-edit-form-async-message">
                    <ValidationMessage For="() => _account.Username" />
                </div>
                <div class="text-sm text-(--klyroo-error-text)" data-testid="form-edit-form-async-summary">
                    <ValidationSummary />
                </div>
                <dl class="m-0 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm text-(--klyroo-text-muted)">
                    <dt>Modified</dt>
                    <dd class="m-0" data-testid="form-edit-form-async-modified" data-modified="@(_editContext.IsModified(_usernameField) ? "true" : "false")">@(_editContext.IsModified(_usernameField) ? "Yes" : "No")</dd>
                    <dt>Check</dt>
                    <dd class="m-0" data-testid="form-edit-form-async-pending">@(_editContext.IsValidationPending(_usernameField) ? "Checking the username…" : "Idle")</dd>
                    <dt>Field classes</dt>
                    <dd class="m-0 font-mono" data-testid="form-edit-form-async-classes">@_editContext.FieldCssClass(_usernameField)</dd>
                    <dt>Service calls</dt>
                    <dd class="m-0 tabular-nums" data-testid="form-edit-form-async-calls">@_calls</dd>
                </dl>
                <div class="flex items-center gap-3">
                    <KlyButton Type="KlyButtonType.Submit" Label="Create account" />
                    <span class="text-sm" role="status" data-testid="form-edit-form-async-outcome">@_outcome</span>
                </div>
            </div>
        </CascadingValue>
    </EditForm>
</div>

@code {
    // The names the simulated service says are taken.
    private static readonly HashSet<string> Taken = new(StringComparer.OrdinalIgnoreCase) { "ada", "admin" };

    private readonly Account _account = new();
    private EditContext _editContext = default!;
    private FormController<Account> _form = default!;
    private FormEditContext _tie = default!;
    private FormField<Account, string> _username = default!;
    private FieldIdentifier _usernameField;
    private int _calls;
    private string _outcome = "";

    protected override void OnInitialized()
    {
        var schema = FormSchema.For<Account>(s =>
        {
            s.FormKey = "edit-form-account";
            s.Field(m => m.Username, f => f.Label("Username").Required().RuleAsync(IsTakenAsync, debounce: TimeSpan.FromMilliseconds(400)));
        });
        _username = schema.Field(m => m.Username);
        _form = new FormController<Account>(schema, _account);
        _editContext = new EditContext(_account);
        _tie = FormEditContext.Attach(_editContext, _form);
        _usernameField = FieldIdentifier.Create(() => _account.Username);
        // The page shows what the edit context knows: it renders again when the form, a field or a message changes.
        _form.Changed += Render;
        _editContext.OnFieldChanged += OnFieldChanged;
        _editContext.OnValidationStateChanged += OnValidationStateChanged;
    }

    // A service call that takes a moment, as a request to the server would.
    private async ValueTask<string?> IsTakenAsync(string username, FormController<Account> form, CancellationToken cancellationToken)
    {
        _calls++;
        Render();
        await Task.Delay(800, cancellationToken);
        return Taken.Contains(username.Trim()) ? "This username is taken" : null;
    }

    // OnValidSubmit runs only once the service has answered for the submitted value: the submit of the EditForm waits for the async rule.
    // The EditForm validates the form but does not submit the controller: ApplyTo writes the values into the model before it is saved.
    private void Created(EditContext context)
    {
        _form.ApplyTo(_account);
        _outcome = $"Account {_account.Username} created.";
        context.MarkAsUnmodified();
    }

    private void Refused(EditContext context) => _outcome = "Fix the errors above.";

    private void Render() => _ = InvokeAsync(StateHasChanged);

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e) => Render();

    private void OnValidationStateChanged(object? sender, ValidationStateChangedEventArgs e) => Render();

    public void Dispose()
    {
        _form.Changed -= Render;
        _editContext.OnFieldChanged -= OnFieldChanged;
        _editContext.OnValidationStateChanged -= OnValidationStateChanged;
        _tie.Dispose();
        _form.Dispose();
    }

    public sealed class Account
    {
        public string Username { get; set; } = "";
    }
}
```

## API

### `KlyFormEngine<TModel>`

Renders a FormSchema`1 as a form: header, optional stepper with the description of the current step, a field grid of columns and the footer actions (Back, Reset, Cancel, Next, Submit). Pass either a FormController`1 through Form or a schema through Schema , with the Model to edit. is inferred from Form , Schema or Model . The component subscribes to Changed and re-renders on every change, and it gives the controller to the components inside it ( KlyFieldTemplate , KlyFormFieldView ).

#### Parameters

| Name | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `CascadeEditContext` | `bool` | `false` | Creates an edit context for the Model (the controller when there is no model), ties the form to it as EditContext does, and cascades it to what the component renders. Ignored when EditContext is set. The default is false : no edit context is created or cascaded. |
| `Class` | `string` |  | Classes added to the root element, merged last so they win over the theme. |
| `EditContext` | `EditContext` |  | A Blazor edit context to tie the form to (see FormEditContext ): the errors of the form show in its ValidationMessage and ValidationSummary , inputs that report a change to it ( InputText , the inputs of other libraries) write into the form, and its Validate validates the form. The component cascades it to what it renders. Its Model should be the model the form edits, so that fields are named by their members ( () => model.Address.City ). Do not add a DataAnnotationsValidator : the rules of the form already run. The default is null . |
| `Enhance` | `bool` | `false` | Posts the form with the enhanced navigation of Blazor ( data-enhance ) when it posts from static server rendering: the page is updated in place instead of loaded again. The default is false . |
| `Form` | `FormController<TModel>` |  | The controller to render. Use it when you need to read or change the form from code. Takes precedence over Schema . |
| `FormName` | `string` |  | The name of the form when the page renders it in static server rendering (no interactivity): the form then posts to the page ( method="post" , an antiforgery token, inputs named after the fields), and the post is read back into the form, validated, and rendered again with its errors; a valid submit writes the model and calls OnSave , then OnSubmit , which may redirect with NavigationManager.NavigateTo (post, redirect, get). It must be unique on the page. Without a name, and in an interactive render mode, the form does not post and nothing changes. See the guide for what works without script. |
| `Model` | `TModel` |  | The model to edit. Its values are the form's starting values, and a submit writes the values back into it (all or nothing, put back when a step fails), so members the form does not show keep their value. Without a model every submit creates a new . A different instance reloads the form, dropping unsaved edits. It is only read by the controller the component creates: with Form , it is only the target of a submit. |
| `OnSave` | `Func<TModel, FormController<TModel>, CancellationToken, Task<bool>>` |  | Your save step: called with the model and the controller of the form after validation and the schema hooks passed (the Model with the values written into it, or a new one), while the form is still submitting (the button shows its saving state, a second submit is refused, Cancel is disabled). Return true when the save succeeded; the form is then clean and OnSubmit is raised. Return false to keep the edits dirty and the form open, after reporting the reason with Boolean) or Boolean) ; the model gets its previous values back. The token is cancelled when the component is disposed. It runs through CancellationToken) . |
| `Schema` | `FormSchema<TModel>` |  | The schema to render when no Form is given. The component creates and owns the controller, and creates a new one when the schema instance changes. |
| `Shell` | `FormShellMode` | `FormShellMode.Inline` | How the form is presented. Anything other than Inline adds a close button to the header when OnCancel is bound. Values: `Inline`, `Modal`, `Drawer`, `Fullscreen`. |
| `ShowReset` | `bool` | `true` | Shows a reset button in the footer while the form is dirty. The default is true . |
| `SubmitLabel` | `string` |  | Text of the submit button. The default is the SubmitLabel of the schema, else the Submit text of the current locale ( Submit ). |

#### Events

| Name | Type | Description |
| :--- | :--- | :--- |
| `OnCancel` | `EventCallback` | Called when the user presses Cancel or the close button. When bound, the Cancel button is shown. |
| `OnSubmit` | `EventCallback<TModel>` | Called with the model after the form is submitted successfully, that is after validation, the schema hooks and OnSave passed. At that point the submission is over: IsSubmitting is false and the form is clean. Do the save itself in OnSave . |

#### Slots

| Name | Type | Description |
| :--- | :--- | :--- |
| `ChildContent` | `RenderFragment` | Templates of the fields ( KlyFieldTemplate ). They draw nothing themselves: they hand their control to the field they name. |
