using System.Runtime.CompilerServices;

namespace Klyroo.Form;

// Rendering state that is not form data (selected tab, revealed passwords, text being typed in a tag, create-option or
// autocomplete input), attached to the engine so every component rendering the same form shares it and it is
// collected with the controller.
internal sealed class FormUiState
{
    private static readonly ConditionalWeakTable<FormEngine, FormUiState> States = new();

    public Dictionary<string, string> ActiveTabs { get; } = new(StringComparer.Ordinal);
    public HashSet<string> RevealedPasswords { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Drafts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> FileInputVersions { get; } = new(StringComparer.Ordinal);

    // The name the form posts under when it renders for a static server post (the FormName of the component, without interactivity), else null: the
    // controls then carry names, the buttons post an action, and what needs script is left out.
    public string? PostName { get; set; }

    public bool Posts => PostName is not null;

    public static FormUiState For(FormEngine engine) => States.GetValue(engine, _ => new FormUiState());
}
