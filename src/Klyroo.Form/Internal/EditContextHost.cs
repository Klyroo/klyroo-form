using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Klyroo.Form.Internal;

// What the four form components do with their EditContext and CascadeEditContext parameters: tie the form to the edit context they were given, or to one
// they create for the model (CascadeEditContext), and cascade it to what they render. Nothing happens, and nothing is cascaded, when neither is set.
internal sealed class EditContextHost : IDisposable
{
    private FormEditContext? _bridge;
    private EditContext? _owned;

    public EditContext? Current => _bridge?.EditContext;

    // Called from OnParametersSet. The model of an edit context the component creates is the model the form edits, else the controller.
    public void Update(EditContext? given, bool cascade, IFormRuntime? form, object? model, Func<Action, Task> dispatch)
    {
        var target = form is null ? null : given ?? (cascade ? OwnedFor(model ?? form) : null);
        if (target is null)
        {
            Release();
            return;
        }
        if (_bridge is not null && ReferenceEquals(_bridge.EditContext, target) && ReferenceEquals(_bridge.Form, form)) return;
        _bridge?.Dispose();
        _bridge = FormEditContext.Attach(target, form!, dispatch);
    }

    // Wraps what the component renders in the cascading edit context, keyed by it, when there is one.
    public RenderFragment Cascade(RenderFragment content) => builder =>
    {
        if (Current is not { } editContext)
        {
            content(builder);
            return;
        }
        builder.OpenComponent<CascadingValue<EditContext>>(0);
        builder.SetKey(editContext);
        builder.AddComponentParameter(1, nameof(CascadingValue<EditContext>.Value), editContext);
        builder.AddComponentParameter(2, nameof(CascadingValue<EditContext>.IsFixed), true);
        builder.AddComponentParameter(3, nameof(CascadingValue<EditContext>.ChildContent), content);
        builder.CloseComponent();
    };

    public void Dispose() => Release();

    private EditContext OwnedFor(object model)
    {
        if (_owned is null || !ReferenceEquals(_owned.Model, model)) _owned = new EditContext(model);
        return _owned;
    }

    private void Release()
    {
        _bridge?.Dispose();
        _bridge = null;
        _owned = null;
    }
}
