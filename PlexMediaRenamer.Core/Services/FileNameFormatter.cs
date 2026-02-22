using System.Text.RegularExpressions;

namespace PlexMediaRenamer.Core.Services;

public static class FileNameFormatter
{
    private static readonly char[] IllegalChars = Path.GetInvalidFileNameChars();
    private static readonly Regex ColonRegex = new(@"\s*:\s*", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

    public static string FormatTvEpisode(
        string seriesName, int startYear,
        int season, int episode,
        string episodeName, List<string> tags, string extension,
        int maxEpisodeInSeason = 0)
    {
        var cleanSeriesName = SanitizeFileName(seriesName);
        var cleanEpisodeName = SanitizeFileName(episodeName);
        var tagString = tags.Count > 0 ? " " + string.Join(" ", tags) : "";

        var episodeWidth = maxEpisodeInSeason >= 100 ? 3 : 2;
        var episodeNum = episode.ToString().PadLeft(episodeWidth, '0');

        return $"{cleanSeriesName} ({startYear}) - S{season:D2}E{episodeNum} - {cleanEpisodeName}{tagString}{extension}";
    }

    public static string FormatMovie(
        string movieName, int releaseYear,
        List<string> tags, string extension)
    {
        var cleanMovieName = SanitizeFileName(movieName);
        var tagString = tags.Count > 0 ? " " + string.Join(" ", tags) : "";

        return $"{cleanMovieName} ({releaseYear}){tagString}{extension}";
    }

    public static string SanitizeFileName(string name)
    {
        // Replace ":" with " - " (with proper spacing)
        name = ColonRegex.Replace(name, " - ");

        // Remove other illegal characters
        foreach (var c in IllegalChars)
        {
            if (c != ':')
            {
                name = name.Replace(c.ToString(), "");
            }
        }

        // Collapse multiple spaces
        name = MultiSpaceRegex.Replace(name, " ").Trim();

        return name;
    }
}
