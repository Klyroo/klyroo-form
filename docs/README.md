# Klyroo.Form documentation

The documentation follows the [Diátaxis](https://diataxis.fr/) structure: a tutorial to build your first form, how-to guides for typed and runtime schemas, reference pages for APIs and platforms, and an explanation of the engine.

## Tutorial

- [Getting started](getting-started.md): install, register, build a contact form headless and then in Blazor, with the typed API.

## How-to guides

- [Guides](guides.md): declare a form from a C# model, custom validation, server errors, async checks, conditional fields, wizards, section pages, dialogs, repeatable rows, prefill and reset, custom controls, uploads, data annotations, testing. All with the typed API.
- [Forms defined at runtime](runtime-forms.md): the runtime mode (`Klyroo.Form.Dynamic`) for forms stored as data, with the same recipes on dictionaries and keys.

## Reference

- [API reference](api-reference.md): every public type and member, generated from the XML documentation.
- [Platforms](platforms.md): render modes, .NET MAUI (Blazor Hybrid and native views), NativeAOT and trimming, known limitations.
- [FAQ](faq.md): troubleshooting, limitations and frequent questions.

## Explanation

- [Concepts](concepts.md): the typed schema and controller, the engine under both modes, validation, steps, submission and the split between the two packages.

## Internals

- [Internal contract (for contributors)](internal-contract.md): the engine, the node tree, the codec and `IFormRuntime`, for the components and the agent bridge that build on them. Not needed to use the library.
