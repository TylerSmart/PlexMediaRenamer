using System.Text.RegularExpressions;
using PlexMediaRenamer.Core.Models;

namespace PlexMediaRenamer.Core.Services;

public static class FileNameParser
{
    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v",
        ".mpg", ".mpeg", ".ts", ".m2ts", ".vob", ".ogv", ".3gp"
    };

    private static readonly Regex TagRegex = new(@"\[([^\]]*)\]", RegexOptions.Compiled);
    private static readonly Regex SeasonEpisodeRegex = new(@"[Ss](\d{1,2})\s*[Ee](\d{1,3})", RegexOptions.Compiled);
    private static readonly Regex YearRegex = new(@"\b((?:19|20)\d{2})\s*$", RegexOptions.Compiled);
    private static readonly Regex CleanupRegex = new(@"[\s._]+", RegexOptions.Compiled);

    public static bool IsMediaFile(string path)
    {
        return MediaExtensions.Contains(Path.GetExtension(path));
    }

    public static ParsedFileInfo Parse(string filePath)
    {
        var info = new ParsedFileInfo
        {
            OriginalPath = filePath,
            Extension = Path.GetExtension(filePath)
        };

        var nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);

        // Extract tags (anything in square brackets)
        var tagMatches = TagRegex.Matches(nameWithoutExt);
        foreach (Match match in tagMatches)
        {
            info.Tags.Add(match.Value);
        }
        nameWithoutExt = TagRegex.Replace(nameWithoutExt, "").Trim();

        // Extract season/episode pattern (e.g., S01E02, S1E2)
        var seMatch = SeasonEpisodeRegex.Match(nameWithoutExt);
        if (seMatch.Success)
        {
            info.Season = int.Parse(seMatch.Groups[1].Value);
            info.Episode = int.Parse(seMatch.Groups[2].Value);
            nameWithoutExt = nameWithoutExt.Remove(seMatch.Index, seMatch.Length).Trim();
        }

        // Extract year (4-digit number, preferring end of string)
        var yearMatch = YearRegex.Match(nameWithoutExt);
        if (yearMatch.Success)
        {
            info.Year = int.Parse(yearMatch.Groups[1].Value);
            nameWithoutExt = nameWithoutExt.Remove(yearMatch.Index, yearMatch.Length).Trim();
        }

        // Clean up remaining title
        info.CleanedTitle = CleanupRegex.Replace(nameWithoutExt, " ").Trim(' ', '-', '.', '_');

        return info;
    }
}
