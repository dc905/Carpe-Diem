using CarpeDiem.Core.Abstractions;
using Microsoft.AspNetCore.Components;

namespace CarpeDiem.Web.Components;

/// <summary>
/// Base class for views that show stored data. It reloads whenever the signed-in user's data changes
/// anywhere (another tab, another device, the quick-add bar, the editor), so every open view stays in sync.
/// </summary>
public abstract class LiveComponent : ComponentBase, IDisposable
{
    [Inject]
    protected IChangeNotifier Notifier { get; set; } = default!;

    [Inject]
    protected IClock Clock { get; set; } = default!;

    protected DateOnly Today { get; private set; }

    /// <summary>False until the first load finishes, so empty states don't flash.</summary>
    protected bool Loaded { get; private set; }

    /// <summary>Reads whatever the view needs from the services.</summary>
    protected abstract Task LoadAsync();

    protected override void OnInitialized() => Notifier.Changed += OnDataChanged;

    protected override async Task OnParametersSetAsync()
    {
        Today = Clock.Today;
        await LoadAsync();
        Loaded = true;
    }

    private void OnDataChanged() => _ = InvokeAsync(async () =>
    {
        Today = Clock.Today;
        await LoadAsync();
        StateHasChanged();
    });

    public virtual void Dispose()
    {
        Notifier.Changed -= OnDataChanged;
        GC.SuppressFinalize(this);
    }
}
