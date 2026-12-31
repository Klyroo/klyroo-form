using Microsoft.JSInterop;

namespace Klyroo.Form;

// The few things the components cannot do with Blazor events: moving focus to an element by id, and the arrow keys of the tabs. Every call is best effort and
// never throws: without JavaScript (prerendering, a disconnected circuit, a test host) the form still works, focus just stays put.
internal sealed class FormJs(IJSRuntime js) : IAsyncDisposable
{
    private const string ModulePath = "./_content/Klyroo.Form/klyroo-form.js";
    private Task<IJSObjectReference?>? _module;

    public async Task FocusAsync(string id)
    {
        try
        {
            var module = await (_module ??= LoadAsync());
            if (module is not null)
            {
                await module.InvokeVoidAsync("focusById", id);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Focus is a convenience: a failing call must not break the form.
        }
    }

    // True once the arrow keys, Home and End move between the tabs of the page. False without JavaScript: every tab must then stay in the Tab order.
    public async Task<bool> EnableTabKeysAsync()
    {
        try
        {
            var module = await (_module ??= LoadAsync());
            return module is not null && await module.InvokeAsync<bool>("enableTabKeys");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The keys are a convenience: the tabs still answer to a click, Enter and Space.
            return false;
        }
    }

    private async Task<IJSObjectReference?> LoadAsync()
    {
        try
        {
            return await js.InvokeAsync<IJSObjectReference>("import", ModulePath);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try
        {
            if (await _module is { } module) await module.DisposeAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The circuit may already be gone.
        }
    }
}
