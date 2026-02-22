namespace PlexMediaRenamer.Core.Models;

public enum RenameAction
{
    Rename,
    MoveToUnknown,
    Skip
}

public class RenameOperation
{
    public required string SourcePath { get; init; }
    public required string DestinationPath { get; init; }
    public required RenameAction Action { get; init; }
    public string? Reason { get; init; }
    public string? Group { get; init; }

    public string OriginalName => Path.GetFileName(SourcePath);

    public string NewName => Action switch
    {
        RenameAction.MoveToUnknown => $"Unknown/{Path.GetFileName(DestinationPath)}",
        RenameAction.Skip => Reason ?? "",
        _ => Path.GetFileName(DestinationPath)
    };
}
