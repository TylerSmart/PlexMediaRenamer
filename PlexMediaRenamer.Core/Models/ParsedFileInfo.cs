namespace PlexMediaRenamer.Core.Models;

public class ParsedFileInfo
{
    public string OriginalPath { get; set; } = "";
    public string CleanedTitle { get; set; } = "";
    public int? Season { get; set; }
    public int? Episode { get; set; }
    public int? Year { get; set; }
    public List<string> Tags { get; set; } = [];
    public string Extension { get; set; } = "";
}
