namespace CarpeDiem.Core.Models;

public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Owner of the project.</summary>
    public string UserId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#4f7cac";

    public int Order { get; set; }

    public bool IsArchived { get; set; }

    public Project Clone() => (Project)MemberwiseClone();
}
