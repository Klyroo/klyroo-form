# Klyroo.Form

Schema-driven forms, validation and wizards for .NET developers, with a headless engine and Blazor components.

[![CI](https://github.com/klyroo/klyroo-form/actions/workflows/ci.yml/badge.svg)](https://github.com/klyroo/klyroo-form/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/vpre/Klyroo.Form.svg)](https://www.nuget.org/packages/Klyroo.Form)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/klyroo/klyroo-form/blob/main/LICENSE) [![Docs](https://img.shields.io/badge/docs-form.klyroo.xyz-f59e0b)](https://form.klyroo.xyz/) [![Discord](https://img.shields.io/badge/discord-join%20the%20community-5865F2?logo=discord&logoColor=white)](https://klyroo.xyz/discord/) [![Good first issues](https://img.shields.io/github/issues/Klyroo/klyroo-form/good%20first%20issue?label=good%20first%20issues&color=7057ff)](https://github.com/Klyroo/klyroo-form/issues?q=is%3Aopen+label%3A%22good+first+issue%22)

[![The Klyroo.Form playground: a contact form with the model, rules and conditions knobs on the left, the live form in the middle and the Razor code on the right](https://raw.githubusercontent.com/Klyroo/klyroo-form/main/.github/assets/playground-light.png)](https://klyroo.xyz/playground/form/)

**[Documentation](https://form.klyroo.xyz/)** · **[Open the playground](https://klyroo.xyz/playground/form/)** · [Getting started](docs/getting-started.md) · [Guides](docs/guides.md) · [Contributing](CONTRIBUTING.md) · **[Discord](https://klyroo.xyz/discord/)**

You declare a form from a C# model with `FormSchema.For<TModel>`: fields, conditions, rules, steps and sections, written with refactor-safe expressions and checked by the compiler. A `FormController<TModel>` holds its state: values typed as your members, touched fields, errors, dirty tracking and step navigation. The controller has no UI dependency, so the same schema can be unit tested, run in a view model, or rendered by the Blazor components. The Blazor layer builds on Klyroo.UI and runs in Interactive Server, WebAssembly and Auto render modes, and in .NET MAUI Blazor Hybrid.

Every page of the documentation uses the typed API except one. A form that only exists as data at runtime, such as one stored as JSON or in a database, uses the runtime mode in `Klyroo.Form.Dynamic`, which is documented apart in [Forms defined at runtime](https://github.com/klyroo/klyroo-form/blob/main/docs/runtime-forms.md).

## Why Klyroo.Form

A schema and a controller replace the code a form usually grows by hand around its inputs, and the parts that are easy to get wrong come with it:

- **The compiler checks the form.** Fields are declared from the members of your model through expressions, `controller.Get(seats)` returns the type of the member, and a setting that does not fit the type of a field (`Range` on a string) does not compile, so a renamed property breaks the build instead of the form.
- **The state lives outside the UI.** `FormController<TModel>` holds values, touched fields, errors, dirty tracking and steps with no UI dependency, so a unit test drives the same schema that `KlyFormEngine<TModel>` renders in Blazor and `Klyroo.Form.Maui` renders as native views.
- **Asynchronous rules do not race.** A `RuleAsync` check is debounced, a stale run is cancelled when the user types again, and submit waits for the pending checks, so an availability check never reports on a value the user has already changed.
- **The model is never half written.** A submit writes every value into your model or none, rolls back when the save fails, and keeps every digit of a `long`, a `decimal` or a `double`.
- **Hidden fields stay out of the result.** A field hidden by a condition, the children of a hidden container and the fields of a skipped step are left out of validation and of the model, so a wizard does not fail on a step the user never saw.
- **Unsaved work is protected.** `KlyFormNavigationGuard` asks before leaving a dirty form, and `ExportDraft()` and `RestoreDraft()` keep a draft across a reload with its original baseline.

The [playground](https://klyroo.xyz/playground/form/) runs the real component in your browser: pick a contact form, a signup wizard, a settings page or an order with repeatable lines, switch the rules and conditions on and off (or read them from DataAnnotations attributes), and watch the typed model, the validation errors and the submitted model update beside the Razor and schema code.

## What you can build

| You want | Start with |
| :--- | :--- |
| A signup wizard that skips a step from an earlier answer | [Build a multi-step wizard](docs/guides.md#build-a-multi-step-wizard) |
| A settings page with a status per section | [Build a settings page with sections](docs/guides.md#build-a-settings-page-with-sections) |
| An edit form that opens in a dialog or a drawer and returns the model | [Open a form in a dialog from anywhere](docs/guides.md#open-a-form-in-a-dialog-from-anywhere) |
| An order form with repeatable lines | [Edit repeatable rows](docs/guides.md#edit-repeatable-rows) |
| A user name checked against your API while the user types | [Check a value against a service while the user types](docs/guides.md#check-a-value-against-a-service-while-the-user-types) |
| The cities of the chosen country, loaded from your API | [Load the options of a field](docs/guides.md#load-the-options-of-a-field) |
| A total that follows what the user types | [Compute a field from others](docs/guides.md#compute-a-field-from-others) |
| A form from a model that already has DataAnnotations attributes | [Read the rules from data annotations](docs/guides.md#read-the-rules-from-data-annotations) |
| Unit tests of a form's rules and steps, without a browser | [Test your forms](docs/guides.md#test-your-forms) |
| A form stored as JSON or in a database | [Build a schema from stored data](docs/runtime-forms.md#build-a-schema-from-stored-data) |

## Features

- **Typed schema**: `FormSchema.For<Order>(s => { s.Field(o => o.Seats, f => f.Range(1, 500)); ... })` declares fields from the members of a C# class and returns a handle per field, so a condition points at an earlier field through a captured local and `controller.Get(seats)` is an `int`. Kind-specific settings (`AsTextarea`, `Range`, `Options`, `AsSwitch`) are extension methods constrained on the type of the value, so a wrong kind does not compile. `Group`, `List`, `MultiSelect`, `Step` and `Section` declare nested objects, repeatable rows, multiple choice, wizards and pages.
- **Headless controller**: `FormController<TModel>` manages values, touched state, errors, dirty tracking, steps and submission with no UI dependency, and `Klyroo.Form.Core` is NativeAOT compatible.
- **Typed components**: `KlyFormEngine<TModel>` and `KlyFormPage<TModel>` render a `FormSchema<TModel>` (or a `FormController<TModel>`) with a `Model`, and infer `TModel` from the markup. `OnSave` receives the model and the controller, `OnSubmit` is raised with it, and a submit writes the values into the model you gave, all or nothing. `KlyFormFieldView` draws one field for a layout of your own, and `KlyFieldTemplate` draws the control of one field with a typed `FormControlContext<TValue>`.
- **Validation**: required and required-when checks, number bounds, password requirements, typed `Rule` and `RuleAsync` rules with a pending state (debounced, stale runs cancelled, awaited by submit), four validation modes and three triggers (blur, input, submit). `ValidateAsync` and `IFormValidator<TModel>` check the whole model on submit, with your services or another validation library.
- **Model binding that cannot lose data**: values move between the form and the model with culture-independent conversions (a `long`, a `decimal` and a `double` keep every digit), a write into a model is all or nothing and rolls back when the save fails, and a value the user did not change keeps its ticks, kind and offset. `Klyroo.Form.DataAnnotations` reads `[Required]`, `[Range]`, `[Display]` and the other attributes into a typed schema, and runs `IValidatableObject` at submit.
- **Server errors**: `SetError` attaches a message to a field, optionally blocking submission until the user edits it.
- **Blazor forms interop**: `CascadeEditContext` (or your own `EditContext`) ties the form to a Blazor edit context, so `ValidationMessage`, `ValidationSummary` and the inputs of other libraries show the errors of the form and write into it. See [Bind the form to an EditContext](https://github.com/klyroo/klyroo-form/blob/main/docs/guides.md#bind-the-form-to-an-editcontext).
- **Static server rendering**: with a `FormName` a form posts without script (antiforgery token, inputs named after the fields, culture-aware numbers and dates, rows, files, wizard steps), and the server validates it and renders its errors. See [Post a form from static server rendering](https://github.com/klyroo/klyroo-form/blob/main/docs/guides.md#post-a-form-from-static-server-rendering).
- **Conditional fields**: `VisibleWhen`, `Required(condition)`, `DisabledWhen` and `skipWhen` are plain delegates evaluated against the controller, and hidden fields, the children of hidden containers and the fields of skipped steps are left out of validation and of the model.
- **Computed fields**: `Computed(form => ...)` works a value out from the others after every change, in a field or in a column of a list, so a total is right before any rule reads it.
- **Loaded options**: `OptionsAsync` loads the choices from your server when the field is shown and again when a field it depends on changes, with the loading state, the failure and the retry button done for you.
- **Dirty tracking**: the controller compares values with an initial snapshot, resets a field or a section, and takes a new snapshot after a successful submit.
- **Wizards and pages**: multi-step forms with skippable steps and async before-next hooks, and sectioned pages that show a completion status per section.
- **Extensible**: `KlyFieldTemplate` swaps the control of a typed field for your markup, `AsCustom(key)` plus `CustomField<TValue>(key, renderer)` registers one for the whole app, and `FormFileValue` fields are checked for `Accept`, `MaxFileSize` and multiple files in the core.
- **Localization**: the built-in texts and validation messages follow the Klyroo.UI locale in twelve languages (English, French and German reviewed, the rest drafts), `AddKlyrooForm(f => f.Texts("fr", t => t with { ... }))` changes them, and `FormMessages` works without Blazor.
- **Unsaved changes**: `KlyFormNavigationGuard` blocks navigation while the form is dirty, and `ExportDraft()` and `RestoreDraft()` keep a draft across a reload with the original baseline, so the restored draft is still dirty.
- **Overlays**: `FormService.CreateFormAsync<TModel>` opens a form in a modal dialog, a side drawer or a fullscreen view hosted by `KlyFormProvider` (on `KlyModal` and `KlySlideover`: focus trap, Escape, focus restored) and returns the result as a task (`FormSubmitOutcome<TModel>` with the submitted model).
- **Agent ready**: `FormController<TModel>` (like the runtime `DynamicFormController`) implements `IFormRuntime`, which lists the fields as `IFormFieldAccess` with JSON read and write (numbers keep their exact digits, a choice matches by value or label) and the rows of a list as `IFormListFieldAccess`, so an agent bridge drives a form without knowing its model type.
- **Runtime mode**: when the fields are only known at runtime, `DynamicFormSchema` and `DynamicFieldSchema` (namespace `Klyroo.Form.Dynamic`) describe the form as data, with values keyed by name, on the same engine. `FormFieldKind` has 33 values, and `KlyDynamicFormEngine` and `KlyDynamicFormPage` render each one. See [Forms defined at runtime](https://github.com/klyroo/klyroo-form/blob/main/docs/runtime-forms.md).

## Packages

| Package | Description |
| :--- | :--- |
| [`Klyroo.Form.Core`](https://www.nuget.org/packages/Klyroo.Form.Core) | Headless engine: the typed `FormSchema` and `FormController<TModel>`, and for forms defined at runtime `DynamicFormSchema`, `DynamicFormController` and `DynamicFormService`. No UI dependency, trimmable, NativeAOT compatible. |
| [`Klyroo.Form`](https://www.nuget.org/packages/Klyroo.Form) | Blazor components `KlyFormEngine<TModel>`, `KlyFormPage<TModel>`, `KlyFormFieldView<TModel>`, `KlyFieldTemplate` and `KlyFormProvider`, `FormService`, and the `AddKlyrooForm()` registration, plus `KlyDynamicFormEngine`, `KlyDynamicFormPage` and `KlyDynamicFieldView` for the runtime mode. Builds on Klyroo.UI and references `Klyroo.Form.Core`. |
| [`Klyroo.Form.DataAnnotations`](https://www.nuget.org/packages/Klyroo.Form.DataAnnotations) | Builds a typed schema from a C# model and its DataAnnotations attributes, and runs `IValidatableObject` and your own validation attributes at submit. References `Klyroo.Form.Core` only, so it also works without Blazor. |

For native .NET MAUI apps without a `BlazorWebView`, the repository also includes [`Klyroo.Form.Maui`](src/Klyroo.Form.Maui/README.md) (built from source over `Klyroo.Form.Core` and `Klyroo.UI.Maui`).

## Prerequisites

To use the library in an app:

- **The .NET 10 or .NET 11 SDK**, and an app that targets `net10.0` or `net11.0`. The packages are prereleases, so every `dotnet add package` command needs `--prerelease`.
- **`Klyroo.Form.Core`** alone (the form controller) runs in any .NET 10 or .NET 11 app, with no other dependency.
- **A Blazor app** for `Klyroo.Form`: a Blazor Web App or a .NET MAUI Blazor Hybrid app. Typing, validation feedback, steps and submit need an interactive render mode (Interactive Server, WebAssembly or Auto). In a WebAssembly or Auto app, register the services in the server project and in the `.Client` project.
- **Klyroo.UI set up in the app.** `Klyroo.Form` brings the Klyroo.UI package, and `AddKlyrooForm()` registers its services, but the layout still needs the Klyroo.UI stylesheets in `<head>` and `<KlyApp>` around the body, as described in the [Klyroo.UI installation](https://github.com/klyroo/klyroo-ui#installation).
- **`<KlyFormProvider @rendermode="InteractiveServer" />` in the layout**, with the render mode of your pages, if you open forms as overlays with `FormService` (or `DynamicFormService` in the runtime mode). Leave the render mode out when the whole app is interactive.
- **A browser with the native popover API**, which Klyroo.UI uses: Chrome and Edge 114, Safari 17 or Firefox 125, or later. In a .NET MAUI app, that means iOS or Mac Catalyst 17, or an Android System WebView 114 or later.
- **Network access on the first build** only if your app self-hosts web fonts (`KlyrooFont`), uses icons outside the built-in set, or compiles Tailwind (`KlyrooTailwind`): the build downloads them once and caches them under `obj/klyroo`. Node.js is not needed.

To build this repository you need the .NET 11 SDK (a newer SDK works too, see `global.json`) and a clone of `klyroo-ui` in the same parent folder: some projects reference it by relative path (`../klyroo-ui/...`). See [Contributing](https://github.com/klyroo/klyroo-form/blob/main/CONTRIBUTING.md).

## Installation

```bash
dotnet add package Klyroo.Form --prerelease
```

For the engine alone, without Blazor, install `Klyroo.Form.Core` instead.

Register the services in `Program.cs` (or `MauiProgram.cs`). It also registers Klyroo.UI:

```csharp
using Klyroo.Form;

builder.Services.AddKlyrooForm();
```

Add the namespace to `_Imports.razor`:

```razor
@using Klyroo.Form
```

The runtime mode lives in its own namespace, `Klyroo.Form.Dynamic`: add it only where you use that mode.

Load the stylesheets in `App.razor`. The theme tokens come from Klyroo.UI and the form classes from this package:

```razor
<link rel="stylesheet" href="@Assets["_content/Klyroo.UI/klyroo.preflight.css"]" />
<link rel="stylesheet" href="@Assets["_content/Klyroo.UI/klyroo.css"]" />
<link rel="stylesheet" href="@Assets["_content/Klyroo.Form/klyroo-form.css"]" />
```

## Quick start

Headless: declare a form from a model, drive it with a controller.

```csharp
using Klyroo.Form;

var schema = FormSchema.For<Contact>(s =>
{
    s.FormKey = "contact";
    s.Field(c => c.Name, f => f.Required());
    s.Field(c => c.Email, f => f.Required().Rule(e => e.Contains('@'), "Enter a valid email address"));
});
var name = schema.Field(c => c.Name);
var email = schema.Field(c => c.Email);
var form = new FormController<Contact>(schema);

form.Set(name, "Alice", markTouched: true);
form.Set(email, "alice", markTouched: true);
Console.WriteLine(form.GetError(email));      // Enter a valid email address
Console.WriteLine(await form.SubmitAsync());  // False

form.Set(email, "alice@example.com");
Console.WriteLine(await form.SubmitAsync((contact, ct) =>
{
    Console.WriteLine($"Send a reply to {contact.Email}");
    return Task.FromResult(true);
}));                                          // True
Console.WriteLine(form.IsDirty);              // False

public sealed class Contact
{
    public string Name { get; set; } = "";

    public string Email { get; set; } = "";

    public Topic Topic { get; set; }

    public string? Message { get; set; }
}

public enum Topic { Sales, Support }
```

Blazor: render the same schema with `KlyFormEngine<TModel>`, in a page that is not called `Contact.razor` (the page and the model would be two classes with one name). It infers `TModel` from `Schema` and `Model`, and the form writes the values into `_contact` when it submits.

```razor
@page "/contact"
@rendermode InteractiveServer

<KlyFormEngine TModel="Contact" Schema="_schema" Model="_contact" SubmitLabel="Send" OnSave="SaveAsync" OnSubmit="Sent" />

@if (_sentTo is not null)
{
    <p>Thanks, we will write to @_sentTo.</p>
}

@code {
    private readonly Contact _contact = new();

    private string? _sentTo;

    // Keep the schema in a field: a new instance makes the component start a new controller.
    private static readonly FormSchema<Contact> _schema = FormSchema.For<Contact>(s =>
    {
        s.Title = "Contact us";
        s.Field(c => c.Name, f => f.Required());
        s.Field(c => c.Email, f => f.Required().Rule(e => e.Contains('@'), "Enter a valid email address"));
        s.Field(c => c.Topic);
        s.Field(c => c.Message, f => f.Required().AsTextarea().MaxLength(500));
    });

    // Call your own service here. Return false to keep the form open with its values.
    private Task<bool> SaveAsync(Contact contact, FormController<Contact> form, CancellationToken ct) => Task.FromResult(true);

    private void Sent(Contact contact) => _sentTo = contact.Email;
}
```

Keep the schema in a field or a static member. `KlyFormEngine<TModel>` creates a new controller whenever it receives a different `FormSchema<TModel>` instance, which discards what the user typed. `TModel="Contact"` is written out because Razor cannot infer it when `OnSubmit` is a method group. A form that is not known until runtime is declared with the runtime mode instead: see [Forms defined at runtime](https://github.com/klyroo/klyroo-form/blob/main/docs/runtime-forms.md).

## Documentation

| | |
| :--- | :--- |
| [Getting started](https://github.com/klyroo/klyroo-form/blob/main/docs/getting-started.md) | Step-by-step first integration |
| [Guides](https://github.com/klyroo/klyroo-form/blob/main/docs/guides.md) | Task-oriented recipes with the typed API |
| [Forms defined at runtime](https://github.com/klyroo/klyroo-form/blob/main/docs/runtime-forms.md) | The runtime mode, for forms stored as data |
| [Concepts](https://github.com/klyroo/klyroo-form/blob/main/docs/concepts.md) | How the library works |
| [Platforms](https://github.com/klyroo/klyroo-form/blob/main/docs/platforms.md) | Render modes, .NET MAUI, NativeAOT |
| [API reference](https://github.com/klyroo/klyroo-form/blob/main/docs/api-reference.md) | Every public type and member |
| [FAQ](https://github.com/klyroo/klyroo-form/blob/main/docs/faq.md) | Troubleshooting and limitations |

## Compatibility

- .NET 10 and .NET 11: the packages target `net10.0` and `net11.0`, and building this repository needs the .NET 11 SDK (`global.json`).
- `Klyroo.Form.Core` has no dependencies, is marked trimmable and AOT compatible, and CI builds it with the AOT and trimming analyzers and publishes and runs the typed headless example (`examples/HeadlessFormExample`) with `PublishAot`, as [Platforms](https://github.com/klyroo/klyroo-form/blob/main/docs/platforms.md) explains.
- `Klyroo.Form` works in Interactive Server, Interactive WebAssembly and Interactive Auto render modes. In Static SSR a form with a `FormName` posts to the server, which validates it and renders it again; without one the markup renders but the controls are not interactive.
- `Klyroo.Form` declares `browser`, `ios`, `android`, `maccatalyst` and `windows` as supported platforms for .NET MAUI Blazor Hybrid. The test suite runs in bUnit, not on devices.
- `Klyroo.Form` is marked trimmable and does not declare NativeAOT compatibility.

## Klyroo ecosystem

Klyroo is a family of independent .NET libraries that compose. Each one has its own repository, versions and releases.

| Library | Description |
| :--- | :--- |
| [Klyroo.UI](https://github.com/klyroo/klyroo-ui) | Accessible Blazor components for the web and .NET MAUI Blazor Hybrid, styled with Tailwind CSS v4 |
| [Klyroo.Query](https://github.com/klyroo/klyroo-query) | Typed query model, URL state sync, and IQueryable / EF Core execution |
| [Klyroo.Table](https://github.com/klyroo/klyroo-table) | Data lists with table and card-grid layouts, filters, selection and actions |
| **[Klyroo.Form](https://github.com/klyroo/klyroo-form)** | Schema-driven forms, validation and wizards |
| [Klyroo.Dashboard](https://github.com/klyroo/klyroo-dashboard) | Dashboard controller, filters and Blazor blocks: stats, gauges, charts, tables and feeds |
| [Klyroo.Display](https://github.com/klyroo/klyroo-display) | Code highlighting, secret and file list components, media player controls and file preview |
| [Klyroo.Spreadsheet](https://github.com/klyroo/klyroo-spreadsheet) | Import wizard for CSV, TSV, Excel and pasted data, with column and value mapping |
| [Klyroo.Guides](https://github.com/klyroo/klyroo-guides) | In-app guides: step-by-step tours across pages, a getting started checklist and progress per user |
| [Klyroo.Agent](https://github.com/klyroo/klyroo-agent) | Bridge that lets AI agents read and act on Klyroo forms, dashboards and imports |
| [Klyroo.Hotkey](https://github.com/klyroo/klyroo-hotkey) | Server-side .NET client for Hotkey cloud browsers, human handoffs and signed webhooks |
| [Klyroo.Stack](https://github.com/klyroo/klyroo-stack) | Meta-package, MCP documentation server and `dotnet new` templates |

## Contributing

Klyroo.Form is built in the open, and a contribution of any size helps, from a typo in a guide to a new field kind. A few places to start:

- **Pick a [good first issue](https://github.com/Klyroo/klyroo-form/issues?q=is%3Aopen+label%3A%22good+first+issue%22).** Each one names the files to touch and how to check the result, and you can ask questions on the issue itself.
- **Review a translation.** Only the English, French and German texts have been reviewed by a native speaker (`FormMessageLocales.ReviewedCodes` and `FormLocales.ReviewedCodes`). If you read Arabic, Chinese, Dutch, Italian, Japanese, Portuguese, Russian or Spanish, a review of one language (its validation messages in `src/Klyroo.Form.Core/Localization` and its component texts in `src/Klyroo.Form/Localization`) is a complete pull request.
- **Try the native MAUI views on a device.** `Klyroo.Form.Maui` is unit tested and built for Android, iOS, Mac Catalyst and Windows in CI, but it has not been run on a device or an emulator. Running a form on one and reporting what differs from the Blazor version is useful on its own.
- **Join the community on [Discord](https://klyroo.xyz/discord/).** Ask for help, show what you build with Klyroo, and talk with the people who write it.
- **Improve the documentation, or ask.** Every documentation page of [form.klyroo.xyz](https://form.klyroo.xyz/) has an "Edit this page" link to its Markdown file in `docs/`, and a question in [Discussions](https://github.com/Klyroo/klyroo-form/discussions) shows us where the docs fall short.

[CONTRIBUTING.md](https://github.com/klyroo/klyroo-form/blob/main/CONTRIBUTING.md) walks you from a fresh clone to an open pull request, with a map of the code. Please follow the [code of conduct](https://github.com/klyroo/klyroo-form/blob/main/CODE_OF_CONDUCT.md), and report security issues privately as described in [SECURITY.md](https://github.com/klyroo/klyroo-form/blob/main/SECURITY.md).

The [contributor graph](https://github.com/Klyroo/klyroo-form/graphs/contributors) lists everyone who has helped build Klyroo.Form.

[![Contributors to Klyroo.Form](https://contrib.rocks/image?repo=Klyroo/klyroo-form)](https://github.com/Klyroo/klyroo-form/graphs/contributors)

## License

[MIT](https://github.com/klyroo/klyroo-form/blob/main/LICENSE)
