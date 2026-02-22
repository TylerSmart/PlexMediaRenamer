using System.Text.RegularExpressions;
using FuzzySharp;
using PlexMediaRenamer.Core.Models;

namespace PlexMediaRenamer.Core.Services;

public class MediaRenamerService(TmdbService tmdbService)
{
    private const int FuzzyMatchThreshold = 70;
    private const int AutoSelectThreshold = 85;

    public Func<string, List<string>, int>? OnDisambiguate { get; set; }

    public async Task<List<RenameOperation>> PlanTvSeriesAsync(
        string directoryPath, bool flatten = false, IProgress<string>? progress = null)
    {
        var operations = new List<RenameOperation>();
        var dirName = Path.GetFileName(
            directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var (searchQuery, _) = ParseDirectoryName(dirName);

        progress?.Report($"Searching for \"{searchQuery}\" on TMDB...");

        var results = await tmdbService.SearchTvAsync(searchQuery);
        if (results.Count == 0)
        {
            progress?.Report("No results found on TMDB.");
            return operations;
        }

        var selected = SelectTvResult(searchQuery, results);
        if (selected == null) return operations;

        if (!TryParseYear(selected.FirstAirDate, out var startYear))
        {
            progress?.Report("Could not determine the series start year.");
            return operations;
        }

        progress?.Report($"Loading episodes for {selected.Name} ({startYear})...");

        var allEpisodes = await LoadAllEpisodesAsync(selected.Id);
        var episodeMap = allEpisodes.ToDictionary(e => (e.Season, e.Episode), e => e.Name);
        var maxEpisodesPerSeason = allEpisodes
            .GroupBy(e => e.Season)
            .ToDictionary(g => g.Key, g => g.Max(e => e.Episode));

        var files = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories)
            .Where(FileNameParser.IsMediaFile)
            .ToList();

        var unknownDir = flatten ? Path.Combine(directoryPath, "Unknown") : null;

        progress?.Report($"Planning renames for {files.Count} file(s)...");

        foreach (var file in files)
        {
            if (unknownDir != null && Path.GetDirectoryName(file)!
                .Equals(unknownDir, StringComparison.OrdinalIgnoreCase))
                continue;

            var parsed = FileNameParser.Parse(file);

            int? matchedSeason = parsed.Season;
            int? matchedEpisode = parsed.Episode;
            string? episodeName = null;

            // PRIORITY 1: Fuzzy match by episode name when a title is present
            if (!string.IsNullOrWhiteSpace(parsed.CleanedTitle))
            {
                var titleForMatching = StripSeriesPrefix(parsed.CleanedTitle, selected.Name);
                if (!string.IsNullOrWhiteSpace(titleForMatching))
                {
                    var match = FuzzyMatchEpisode(titleForMatching, allEpisodes);
                    if (match != null)
                    {
                        matchedSeason = match.Value.Season;
                        matchedEpisode = match.Value.Episode;
                        episodeName = match.Value.Name;
                    }
                }
            }

            // PRIORITY 2: Fall back to S##E## lookup when name match failed
            if (episodeName == null && matchedSeason.HasValue && matchedEpisode.HasValue)
            {
                episodeMap.TryGetValue((matchedSeason.Value, matchedEpisode.Value), out episodeName);
            }

            if (matchedSeason.HasValue && matchedEpisode.HasValue && episodeName != null)
            {
                var maxEp = maxEpisodesPerSeason.GetValueOrDefault(matchedSeason.Value, 0);
                var newName = FileNameFormatter.FormatTvEpisode(
                    selected.Name, startYear,
                    matchedSeason.Value, matchedEpisode.Value,
                    episodeName, parsed.Tags, parsed.Extension,
                    maxEp);

                var newPath = flatten
                    ? Path.Combine(directoryPath, newName)
                    : Path.Combine(Path.GetDirectoryName(file)!, newName);

                if (string.Equals(file, newPath, StringComparison.OrdinalIgnoreCase))
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = newPath,
                        Action = RenameAction.Skip,
                        Reason = "Already named correctly",
                        Group = dirName
                    });
                }
                else if (File.Exists(newPath))
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = newPath,
                        Action = RenameAction.Skip,
                        Reason = "Destination already exists",
                        Group = dirName
                    });
                }
                else
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = newPath,
                        Action = RenameAction.Rename,
                        Group = dirName
                    });
                }
            }
            else if (flatten)
            {
                var destPath = Path.Combine(unknownDir!, Path.GetFileName(file));

                if (string.Equals(file, destPath, StringComparison.OrdinalIgnoreCase))
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = destPath,
                        Action = RenameAction.Skip,
                        Reason = "Already in Unknown folder",
                        Group = dirName
                    });
                }
                else if (File.Exists(destPath))
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = destPath,
                        Action = RenameAction.Skip,
                        Reason = "Destination already exists in Unknown",
                        Group = dirName
                    });
                }
                else
                {
                    operations.Add(new RenameOperation
                    {
                        SourcePath = file,
                        DestinationPath = destPath,
                        Action = RenameAction.MoveToUnknown,
                        Group = dirName
                    });
                }
            }
            else
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = file,
                    Action = RenameAction.Skip,
                    Reason = "Could not match episode",
                    Group = dirName
                });
            }
        }

        return operations;
    }

    public async Task<List<RenameOperation>> PlanMoviesAsync(
        string directoryPath, IProgress<string>? progress = null)
    {
        var operations = new List<RenameOperation>();
        var files = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories)
            .Where(FileNameParser.IsMediaFile)
            .ToList();

        progress?.Report($"Found {files.Count} media file(s)...");

        foreach (var file in files)
        {
            var parsed = FileNameParser.Parse(file);
            var searchQuery = parsed.CleanedTitle;

            if (string.IsNullOrWhiteSpace(searchQuery))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = file,
                    Action = RenameAction.Skip,
                    Reason = "No title detected"
                });
                continue;
            }

            progress?.Report($"Searching for \"{searchQuery}\"...");
            var results = await tmdbService.SearchMovieAsync(searchQuery);

            if (results.Count == 0)
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = file,
                    Action = RenameAction.Skip,
                    Reason = "No TMDB results"
                });
                continue;
            }

            var selected = SelectMovieResult(searchQuery, parsed.Year, results);
            if (selected == null)
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = file,
                    Action = RenameAction.Skip,
                    Reason = "Skipped by user"
                });
                continue;
            }

            if (!TryParseYear(selected.ReleaseDate, out var releaseYear))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = file,
                    Action = RenameAction.Skip,
                    Reason = "Unknown release year"
                });
                continue;
            }

            var newName = FileNameFormatter.FormatMovie(
                selected.Title, releaseYear,
                parsed.Tags, parsed.Extension);

            var newPath = Path.Combine(Path.GetDirectoryName(file)!, newName);

            if (string.Equals(file, newPath, StringComparison.OrdinalIgnoreCase))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Skip,
                    Reason = "Already named correctly"
                });
            }
            else if (File.Exists(newPath))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Skip,
                    Reason = "Destination already exists"
                });
            }
            else
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Rename
                });
            }
        }

        return operations;
    }

    public async Task<List<RenameOperation>> PlanMovieDirectoryAsync(
        string directoryPath, IProgress<string>? progress = null)
    {
        var operations = new List<RenameOperation>();
        var dirName = Path.GetFileName(
            directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var (searchQuery, yearHint) = ParseDirectoryName(dirName);

        progress?.Report($"Searching for \"{searchQuery}\" on TMDB...");
        var results = await tmdbService.SearchMovieAsync(searchQuery);

        if (results.Count == 0)
        {
            progress?.Report($"No TMDB results for \"{searchQuery}\".");
            return operations;
        }

        var selected = SelectMovieResult(searchQuery, yearHint, results);
        if (selected == null) return operations;

        if (!TryParseYear(selected.ReleaseDate, out var releaseYear))
        {
            progress?.Report($"Could not determine release year for: {selected.Title}");
            return operations;
        }

        var files = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories)
            .Where(FileNameParser.IsMediaFile)
            .ToList();

        foreach (var file in files)
        {
            var fileParsed = FileNameParser.Parse(file);

            var newName = FileNameFormatter.FormatMovie(
                selected.Title, releaseYear,
                fileParsed.Tags, fileParsed.Extension);

            var newPath = Path.Combine(Path.GetDirectoryName(file)!, newName);

            if (string.Equals(file, newPath, StringComparison.OrdinalIgnoreCase))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Skip,
                    Reason = "Already named correctly",
                    Group = dirName
                });
            }
            else if (File.Exists(newPath))
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Skip,
                    Reason = "Destination already exists",
                    Group = dirName
                });
            }
            else
            {
                operations.Add(new RenameOperation
                {
                    SourcePath = file,
                    DestinationPath = newPath,
                    Action = RenameAction.Rename,
                    Group = dirName
                });
            }
        }

        return operations;
    }

    public static void ExecutePlan(List<RenameOperation> operations, Func<RenameOperation, bool>? confirmOperation = null)
    {
        foreach (var op in operations)
        {
            if (op.Action == RenameAction.Skip)
                continue;

            if (confirmOperation != null && !confirmOperation(op))
                continue;

            var destDir = Path.GetDirectoryName(op.DestinationPath)!;
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            File.Move(op.SourcePath, op.DestinationPath);
        }
    }

    public static void CleanEmptyDirectories(string root)
    {
        foreach (var dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length))
        {
            var dirName = Path.GetFileName(dir);
            if (string.Equals(dirName, "Unknown", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }
        }
    }

    private TmdbTvResult? SelectTvResult(string query, List<TmdbTvResult> results)
    {
        if (results.Count == 1)
            return results[0];

        if (Fuzz.Ratio(query.ToLowerInvariant(), results[0].Name.ToLowerInvariant()) >= AutoSelectThreshold)
            return results[0];

        var candidates = results.Take(5).ToList();
        var options = candidates.Select(r =>
        {
            var year = FormatYearFromDate(r.FirstAirDate);
            return $"{r.Name} ({year}) - {Truncate(r.Overview, 80)}";
        }).ToList();

        if (OnDisambiguate == null)
            return candidates[0];

        var index = OnDisambiguate($"Multiple matches found for \"{query}\". Select one:", options);
        return index >= 0 && index < candidates.Count ? candidates[index] : null;
    }

    private TmdbMovieResult? SelectMovieResult(string query, int? yearHint, List<TmdbMovieResult> results)
    {
        if (yearHint.HasValue)
        {
            var yearStr = yearHint.Value.ToString();
            var yearMatch = results.FirstOrDefault(r =>
                !string.IsNullOrEmpty(r.ReleaseDate) && r.ReleaseDate.StartsWith(yearStr));
            if (yearMatch != null)
                return yearMatch;
        }

        if (results.Count == 1)
            return results[0];

        if (Fuzz.Ratio(query.ToLowerInvariant(), results[0].Title.ToLowerInvariant()) >= AutoSelectThreshold)
            return results[0];

        var candidates = results.Take(5).ToList();
        var options = candidates.Select(r =>
        {
            var year = FormatYearFromDate(r.ReleaseDate);
            return $"{r.Title} ({year}) - {Truncate(r.Overview, 80)}";
        }).ToList();

        if (OnDisambiguate == null)
            return candidates[0];

        var index = OnDisambiguate($"Multiple matches found for \"{query}\". Select one:", options);
        return index >= 0 && index < candidates.Count ? candidates[index] : null;
    }

    private async Task<List<(int Season, int Episode, string Name)>> LoadAllEpisodesAsync(int seriesId)
    {
        var details = await tmdbService.GetTvDetailsAsync(seriesId);
        if (details == null)
            return [];

        var allEpisodes = new List<(int Season, int Episode, string Name)>();

        foreach (var season in details.Seasons.Where(s => s.SeasonNumber >= 0))
        {
            var seasonDetails = await tmdbService.GetSeasonDetailsAsync(seriesId, season.SeasonNumber);
            if (seasonDetails == null) continue;

            foreach (var ep in seasonDetails.Episodes)
            {
                allEpisodes.Add((ep.SeasonNumber, ep.EpisodeNumber, ep.Name));
            }
        }

        return allEpisodes;
    }

    private static (int Season, int Episode, string Name)? FuzzyMatchEpisode(
        string title, List<(int Season, int Episode, string Name)> episodes)
    {
        var bestScore = 0;
        (int Season, int Episode, string Name)? bestMatch = null;

        foreach (var ep in episodes)
        {
            var score = Fuzz.Ratio(title.ToLowerInvariant(), ep.Name.ToLowerInvariant());
            if (score > bestScore)
            {
                bestScore = score;
                bestMatch = ep;
            }
        }

        return bestScore >= FuzzyMatchThreshold ? bestMatch : null;
    }

    private static string StripSeriesPrefix(string cleanedTitle, string seriesName)
    {
        var result = cleanedTitle.Replace(seriesName, "", StringComparison.OrdinalIgnoreCase).Trim();
        result = Regex.Replace(result, @"\(\d{4}\)", "").Trim();
        return result.Trim(' ', '-', '.', '_');
    }

    private static (string SearchQuery, int? Year) ParseDirectoryName(string dirName)
    {
        int? year = null;
        var yearMatch = Regex.Match(dirName, @"\((\d{4})\)\s*$");
        if (yearMatch.Success)
            year = int.Parse(yearMatch.Groups[1].Value);

        var query = Regex.Replace(dirName, @"\s*\(\d{4}\)", "").Trim();
        query = Regex.Replace(query, @"\[[^\]]*\]", "").Trim();
        query = query.Trim(' ', '-', '.', '_');

        return (string.IsNullOrWhiteSpace(query) ? dirName : query, year);
    }

    private static bool TryParseYear(string? dateStr, out int year)
    {
        year = 0;
        return dateStr != null && dateStr.Length >= 4 && int.TryParse(dateStr[..4], out year);
    }

    private static string FormatYearFromDate(string? dateStr)
    {
        return dateStr != null && dateStr.Length >= 4 ? dateStr[..4] : "????";
    }

    private static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Length <= maxLength ? text : text[..maxLength] + "...";
    }
}
