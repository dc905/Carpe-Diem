using CarpeDiem.Core.Abstractions;
using Microsoft.AspNetCore.Components;

namespace CarpeDiem.Web.Components;

/// <summary>
/// Base class for views that show stored data. It reloads whenever the data changes anywhere
/// (another tab, the quick-add bar, the editor), so every open view stays in sync.
/// </summary>
public abstract class LiveComponent : ComponentBase, IDisposable
{
    [Inject]
    protected IChangeNotifier Notifier { get; set; } = default!;

    [Inject]
    protected IClock Clock { get; set; } = default!;

    protected DateOnly Today { get; private set; }

    /// <summary>Reads whatever the view needs from the services.</summary>
    protected abstract void Load();

    protected override void OnInitialized() => Notifier.Changed += OnDataChanged;

    protected override void OnParametersSet()
    {
        Today = Clock.Today;
        Load();
    }

    private void OnDataChanged() => _ = InvokeAsync(() =>
    {
        Today = Clock.Today;
        Load();
        StateHasChanged();
    });

    public virtual void Dispose()
    {
        Notifier.Changed -= OnDataChanged;
        GC.SuppressFinalize(this);
    }
}
