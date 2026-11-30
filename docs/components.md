# Components

7 pages, each with the live examples above their code, then the parameters, events and slots of its components. The same examples run in full, with their state, on [klyroo.xyz](https://klyroo.xyz/components); the [API reference](api-reference.md) lists every public type.

## All components

- [FormEngine](components/form-engine.md)\
  Renders a form declared from a C# model with FormSchema.For&lt;TModel>: fields, rules, conditions, repeatable rows and steps, with a header, a stepper and the footer actions.
- [FormPage](components/form-page.md)\
  Renders a form whose fields are declared in sections as a page: a sidebar lists each section with its status (complete, pending, invalid or optional) and each section is a card.
- [FormFields](components/form-fields.md)\
  Draws one field of a typed form where you want it (KlyFormFieldView) or replaces the control of a field with your own markup (KlyFieldTemplate), while the library still draws the label, description, help and error.
- [FormErrorsAndGuard](components/form-errors-and-guard.md)\
  Lists the errors of a form and announces them (KlyFormErrorSummary), and blocks navigation while a form has unsaved changes (KlyFormNavigationGuard).
- [FormProvider](components/form-provider.md)\
  Hosts the forms opened from code with FormService (typed) and DynamicFormService (runtime), in a modal, a drawer or full screen.
- [DynamicForm](components/dynamic-form.md)\
  Renders a form that is plain data, a DynamicFormSchema of DynamicFieldSchema, for the cases where the fields are not known when you compile, such as a form stored as JSON.
- [DynamicFormPage](components/dynamic-form-page.md)\
  The page layout of a runtime form (KlyDynamicFormPage), a sidebar with the status of each section and one card per section, and KlyDynamicFieldView, which draws one field of a DynamicFormController by key where you want it.
