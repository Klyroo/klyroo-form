# Contributing to klyroo-form

Thanks for helping build Klyroo. This guide takes you from a fresh clone to a merged pull request: what kind of help is most useful, how to get a working build, where the code lives, and what a reviewer looks for. Klyroo is a family of independent repositories, each with its own issues, tests, versions and releases, so a change usually belongs to exactly one of them. This one is **Klyroo.Form**, the forms.

## Ways to contribute

You do not need to write C# to make a difference here, and none of these needs permission first:

| Contribution | Where to start | Good to know |
| :--- | :--- | :--- |
| Fix a small, well-scoped problem | Issues labelled [good first issue](https://github.com/Klyroo/klyroo-form/issues?q=is%3Aopen+label%3A%22good+first+issue%22) | Each one names the files involved and how to check the result. Comment on it to say you are taking it. |
| Review a translation | `src/Klyroo.Form.Core/Localization` and `src/Klyroo.Form/Localization` | Only `en`, `fr` and `de` are listed in `FormMessageLocales.ReviewedCodes` and `FormLocales.ReviewedCodes`. A language has two files, its validation messages (`FormMessageLocales.<Code>.cs`) and its component texts (`FormLocales.<Code>.cs`). A native speaker's review of both, with its code added to the two lists and to the assertions of `tests/Klyroo.Form.Tests/LocalizationTests.cs`, is a complete pull request. |
| Improve the docs | `README.md` and `docs/` | Every documentation page of [form.klyroo.xyz](https://form.klyroo.xyz/) links to its source with "Edit this page". A clearer sentence, a missing step or a fixed example all count. |
| Add a test | `tests/Klyroo.Form.Tests` (bUnit and xUnit) and `tests/Klyroo.Form.Maui.Tests` | A test that pins down a behavior the docs promise but no test checks is always welcome. |
| Try the native MAUI views | `src/Klyroo.Form.Maui` | The views are unit tested and built in CI but have never run on a device or an emulator. Its README lists the known differences from the Blazor components; anything else you find is a good issue to open, then fix. |
| Help someone else | [Discord](https://klyroo.xyz/discord/), [Discussions](https://github.com/Klyroo/klyroo-form/discussions) and open issues | Reproducing a reported bug, or answering a question you know the answer to, saves a maintainer time. |

For anything larger than a bug fix (a new field kind, a new parameter, a change of behavior), open an issue or a discussion first so the design is agreed before you write code. That conversation avoids a pull request that cannot be merged as written.

## Your first pull request

1. **Clone the repository next to its siblings.** Projects reference Klyroo.UI by relative path (`../klyroo-ui`), and CI checks out every sibling the same way, so the simplest setup is the whole family in one folder:

   ```bash
   mkdir klyroo && cd klyroo
   for r in ui query db table form dashboard display spreadsheet guides agent hotkey stack; do
     git clone https://github.com/klyroo/klyroo-$r.git
   done
   cd klyroo-form
   ```

   Fork `klyroo-form` on GitHub first if you do not have write access, and clone your fork in its place. Only `klyroo-ui` is needed to build this repository; `klyroo-stack` is needed to preview the documentation site.

2. **Install the .NET 11 SDK.** `global.json` pins 11.0.100 and rolls forward to a newer major. Install it from [dot.net](https://dot.net). The packages target `net10.0` and `net11.0`, and the .NET 11 SDK builds both (CI also installs the .NET 10 SDK).

3. **Build and run the tests** to confirm your setup before you change anything:

   ```bash
   dotnet build Klyroo.Form.slnx -c Release
   dotnet test Klyroo.Form.slnx -c Release --no-build
   ```

4. **Branch, change, test.** Name the branch after the change (`fix/wizard-skip-focus`, `docs/async-rule-example`), make the change with a test, and run the tests again.

5. **Format and open the pull request.** Run `dotnet format Klyroo.Form.slnx --include src/ tests/` on the files you touched, push, and open a pull request against `main`. The template lists what the reviewer will check.

## How the code is organised

```mermaid
flowchart LR
    FC["Klyroo.Form.Core<br/>schema, controller, engine, messages"] --> F["Klyroo.Form<br/>Blazor components"]
    UI["Klyroo.UI<br/>(klyroo-ui)"] --> F
    FC --> DA["Klyroo.Form.DataAnnotations<br/>schema from attributes"]
    FC --> FM["Klyroo.Form.Maui<br/>native MAUI views"]
    UIM["Klyroo.UI.Maui<br/>(klyroo-ui)"] --> FM
```

`Klyroo.Form.Core` has no package or project dependency and is checked by the NativeAOT and trimming analyzers in CI, so code there must not use reflection that the trimmer cannot see. `Klyroo.Form` holds the Blazor components and depends on Klyroo.UI for the controls. `Klyroo.Form.DataAnnotations` references the core only, so it works without Blazor; CI runs the trimming analyzers on it.

| Path | What lives there |
| :--- | :--- |
| `src/Klyroo.Form.Core/Typed` | The typed API: `FormSchema.For<TModel>`, the schema and field builders, the kind-specific extensions (`Range`, `AsTextarea`, `Options`) and `FormController<TModel>`. |
| `src/Klyroo.Form.Core/Engine` | The engine every controller wraps: `FormEngine` (split into async rules, drafts and errors), the node tree, the codec that converts values, JSON coercion and the all-or-nothing write into the model. |
| `src/Klyroo.Form.Core/Dynamic` | The runtime mode: `DynamicFormSchema` and its compiler, `DynamicFormController` and `DynamicFormService`. |
| `src/Klyroo.Form.Core/Localization` | `FormMessageLocales`: the validation messages, one file per locale. |
| `src/Klyroo.Form.Core/*.cs` | The types shared by both modes: `FormMessages`, `FormFileValue`, `FormDraft`, `FormValueConverter`, `IFormRuntime` and the enums. |
| `src/Klyroo.Form/Kly*.razor` | The public components: `KlyFormEngine`, `KlyFormPage`, `KlyFormFieldView`, `KlyFieldTemplate`, `KlyFormProvider`, `KlyFormErrorSummary`, `KlyFormNavigationGuard` and their `KlyDynamic*` counterparts. |
| `src/Klyroo.Form/Internal` | What the components share: the form and page shells, the view of one field node and the registry of custom field templates. |
| `src/Klyroo.Form/Localization` | `FormLocales`: the texts of the components, one file per locale. |
| `src/Klyroo.Form/wwwroot` | `klyroo-form.css`, `klyroo-form.theme.css` (its classes as a list, for an app that compiles Tailwind) and `klyroo-form.js`, a small readable module that moves focus to a field. The components work without it. |
| `build/build-css.sh` | Regenerates `klyroo-form.css` and `klyroo-form.theme.css` from the sources with the Tailwind CLI (see [The stylesheet](#the-stylesheet)). |
| `src/Klyroo.Form.DataAnnotations` | The convention that turns attributes into a typed schema, and the validator that runs `IValidatableObject` at submit. |
| `src/Klyroo.Form.Maui` | The native .NET MAUI views over `Klyroo.Form.Core` and `Klyroo.UI.Maui` (see below). |
| `tests/Klyroo.Form.Tests` | bUnit tests of the components and xUnit tests of the core and of DataAnnotations. |
| `tests/Klyroo.Form.Maui.Tests` | Unit tests of the native views on the plain `net11.0` target. |
| `examples/HeadlessFormExample` | A console app that uses `Klyroo.Form.Core` alone. |
| `skills/klyroo-form/SKILL.md` | The agent skill that describes the API to coding assistants. Keep it in line with a change to the public API. |
| `docs/` | The pages of [form.klyroo.xyz](https://form.klyroo.xyz/). Some are generated: see the documentation site section. |

[Concepts](docs/concepts.md) explains how a schema, a controller and the components fit together, and [the internal contract](docs/internal-contract.md) describes the engine, the node tree and the codec: read it before a change to `src/Klyroo.Form.Core/Engine`.

## Build, test, format

```bash
dotnet build Klyroo.Form.slnx -c Release
dotnet test Klyroo.Form.slnx -c Release --no-build
dotnet format Klyroo.Form.slnx --include src/ tests/   # fix formatting of the files you touched
```

The build treats warnings as errors and nullable reference types are enabled everywhere: fix a warning instead of suppressing it, and justify any `#pragma` or `[SuppressMessage]` in the code.

## The native MAUI views

`src/Klyroo.Form.Maui` is not part of `Klyroo.Form.slnx`: it needs the MAUI workload, and its own `Directory.Build.props` keeps it apart from the settings of the rest of the repository. It targets `net11.0` (the unit tests run on it) and `net11.0-android`, plus iOS and Mac Catalyst outside Linux and Windows on Windows. The `MAUI` workflow builds it for every platform on each pull request.

```bash
dotnet workload install maui-android
dotnet build src/Klyroo.Form.Maui -f net11.0
dotnet test --project tests/Klyroo.Form.Maui.Tests
```

A change to a Blazor component that has a native counterpart should keep the two in line, or say in the pull request what differs; [its README](src/Klyroo.Form.Maui/README.md) lists the differences that are known today.

## The stylesheet

`src/Klyroo.Form/wwwroot/klyroo-form.css` is generated: the Tailwind CSS v4 theme variables and the utility classes that the sources of `src/Klyroo.Form` use, so an app needs no Tailwind build of its own. Do not edit it by hand. When your change adds or removes a utility class, run `build/build-css.sh` and commit both files with the change. The script also writes `klyroo-form.theme.css`, which `buildTransitive/Klyroo.Form.targets` copies to `obj/klyroo/` of the app, and fails when compiling that list does not give the same stylesheet. The script compiles with the Tailwind CLI 4.3.5 that the Klyroo.UI build caches under `~/.klyroo/tailwind/` (building the documentation site fetches it), and its header explains how to point it at another binary.

## Documentation site

`README.md` and the pages of `docs/` are published as a site at https://form.klyroo.xyz/ by `.github/workflows/docs.yml`, on every push to `main` that touches them. The site reads the files as they are (the title of a page is its first heading), so edit the Markdown. What the Markdown cannot say is in `docs/site.yml`: the title and tagline of the home page, the install command, the NuGet packages linked from the header, the order and grouping of the pages and the accent color. The site itself is built from the klyroo-stack repository (`docs-site/`, whose README lists every setting).

Two parts are generated, so do not edit them by hand. `docs/api-reference.md` comes from the compiled assemblies and their XML documentation. `docs/components.md`, the pages in `docs/components/` and the block between the `generated components navigation` markers of `docs/site.yml` are written by `build/Klyroo.Stack.DocsBundle` in klyroo-stack (`--component-pages`), so a change to them belongs there.

A few rules keep the README and the site in agreement:

- The site does not render raw HTML, so write plain Markdown.
- The home page reads the `Features` list, the `Packages` table and the `Klyroo ecosystem` table of the README: keep their headings and their shape.
- A line made only of linked images (the badges, the screenshot, the contributors) is shown on GitHub and left out of the site, which has its own header and demonstration.
- Images use absolute `https://` addresses, and an image stored in the repository is linked through `https://raw.githubusercontent.com/...`: the site does not serve files from the repository.

Preview it from the folder that holds this repository, `klyroo-stack` and `klyroo-ui`:

```bash
dotnet run -c Release --project klyroo-stack/docs-site/Klyroo.Docs.Site -- --repo klyroo-form   # http://localhost:5000/
```

The build of the site stops on a link, an anchor or a file that leads nowhere, so a link to another page of `docs/` or to a file of the repository has to be right.

## Workflow

1. **Discuss first** for anything larger than a bug fix: open an issue (or comment on an existing one) so the design is agreed before you write code.
2. **Fork and branch** from `main`. Name the branch after the change: `feat/<short-topic>`, `fix/<short-topic>`, `docs/<short-topic>`, `refactor/...`, `test/...`, `ci/...` or `chore/...`.
3. **Commit** with [Conventional Commits](https://www.conventionalcommits.org/):

   ```text
   <type>(<optional scope>): <summary in the imperative, lower case, no period>

   <body: what and why, wrapped at 100 columns>

   BREAKING CHANGE: <what breaks and how to migrate>   # only when it applies
   ```

   Types: `feat`, `fix`, `docs`, `refactor`, `perf`, `test`, `build`, `ci`, `chore`. A `!` after the type (`feat!:`) or a `BREAKING CHANGE:` footer marks a breaking change.
4. **Open a pull request** against `main` and fill in the template. A draft pull request is a good way to ask for early feedback on a direction.

## What a pull request needs

- **One concern per pull request.** Unrelated refactors or reformatting go in their own pull request.
- **Tests.** A bug fix comes with a test that fails without it; a feature comes with tests of its public behavior. Never delete or disable a test to make a build pass: fix the cause, or explain in the pull request why the test was wrong.
- **Public API.** Every public type and member has XML documentation. A change to a public API is called out in the pull request; a breaking one needs a `BREAKING CHANGE:` footer and an entry in `CHANGELOG.md`.
- **Documentation.** Update `README.md` and `docs/` when behavior or usage changes. Examples must compile against the real API: never document an API that does not exist.
- **Changelog.** Add a line under `## [Unreleased]` in `CHANGELOG.md` for any user-visible change.
- **CI is green**: restore, build, tests, NativeAOT/trimming analyzers where they apply, and packaging.

## Review

A maintainer reviews every pull request. Expect questions about the public API, render modes (Static SSR, Interactive Server, WebAssembly, MAUI Blazor Hybrid), accessibility and NativeAOT compatibility: they are the places where a change that works in one app can break another. At least one maintainer approval and a green CI are required; the pull request is squash-merged, so its title must be a valid Conventional Commit. If a review asks for changes, push new commits to the same branch rather than force-pushing, so the reviewer can see what changed since their last pass.

## Versioning and releases

Klyroo.Form follows [Semantic Versioning](https://semver.org/). While the version is `0.x`, minor versions may contain breaking changes, always listed in the changelog. [Versioning and migration](https://github.com/Klyroo/klyroo-stack/blob/main/docs/versioning.md) has the full policy: what the promise covers and how an API is removed. Packing compares the public API with the last release (`Directory.Build.targets`) and fails on a break: after a release, set `PackageValidationBaselineVersion` to it. The version lives in `build/Version.props` (`VersionPrefix` / `VersionSuffix`) and is the same in the twelve Klyroo repositories, which release together. Maintainers release by bumping it in each of them, moving the `Unreleased` changelog entries under the new version, and running `build/tag-release.sh` from klyroo-stack: it checks that every repository is clean, on an up-to-date `main`, at that version and with a changelog section for it, then `--tag` creates the `v<version>` tags without pushing them. Pushing the tags starts the release workflows. Each one waits for the same tag in the sibling repositories and builds them at that tag, checks that the tag matches the version, builds, tests, packs, and waits for approval before publishing to NuGet and creating the GitHub Release.

## Issues

- **Bug**: use the bug template, with the package version, the render mode or platform, and a minimal reproduction.
- **Feature**: use the feature template and describe the problem before the solution.
- **Documentation**: use the documentation template, with the page and what is wrong or missing.
- **Security**: never in a public issue; follow [SECURITY.md](./SECURITY.md).
- **Question**: ask on [Discord](https://klyroo.xyz/discord/) for a quick answer, or in [GitHub Discussions](https://github.com/Klyroo/klyroo-form/discussions) when the answer should stay findable.

## Recognition

Once your first pull request is merged, your name appears in the [contributor graph](https://github.com/Klyroo/klyroo-form/graphs/contributors) of the repository, and in the contributors image of the README the next time contrib.rocks refreshes it.

By contributing you agree that your contribution is licensed under the [MIT License](./LICENSE) and that you follow the [Code of Conduct](./CODE_OF_CONDUCT.md).
