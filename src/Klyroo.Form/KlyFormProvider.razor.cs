using Klyroo.Form.Dynamic;
namespace Klyroo.Form;

/// <summary>
/// Host of the overlay forms opened with <see cref="FormService"/> (typed) and <see cref="DynamicFormService"/> (runtime). Mount one instance in the layout
/// with the render mode of your pages (<c>&lt;KlyFormProvider @rendermode="InteractiveServer" /&gt;</c>, or without one when the whole app is interactive), and call <see cref="FormService.CreateFormAsync{TModel}(FormSchema{TModel}, FormOverlayOptions{TModel})"/> or <see cref="DynamicFormService.CreateFormAsync"/> from anywhere in the same scope.
/// </summary>
public sealed partial class KlyFormProvider
{
}
