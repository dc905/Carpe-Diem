namespace CarpeDiem.Core.Abstractions;

/// <summary>Whole-account operations on the signed-in user's data.</summary>
public interface IAccountDataService
{
    /// <summary>All of the user's habits, check-ins, projects, tasks and completions as JSON.</summary>
    Task<byte[]> ExportAsync();

    /// <summary>Replaces the user's data with a previous export.</summary>
    Task ImportAsync(Stream json);

    /// <summary>Deletes all of the user's habits, tasks and projects (the account itself stays).</summary>
    Task DeleteAllAsync();

    Task<bool> IsEmptyAsync();
}
