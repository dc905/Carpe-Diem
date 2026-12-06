namespace CarpeDiem.Core.Abstractions;

/// <summary>Raised after any data changes, so open views can refresh.</summary>
public interface IChangeNotifier
{
    event Action? Changed;
}
