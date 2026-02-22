using DotNetEnv;
using PlexMediaRenamer.Core.Models;
using PlexMediaRenamer.Core.Services;
using Spectre.Console;

// Search for .env file starting from the current directory, walking up
var searchDir = Directory.GetCurrentDirectory();
var envLoaded = false;
while (searchDir != null)
{
    var envFile = Path.Combine(searchDir, ".env");
    if (File.Exists(envFile))
    {
        Env.Load(envFile);
        envLoaded = true;
        break;
    }
    searchDir = Directory.GetParent(searchDir)?.FullName;
}

if (!envLoaded)
{
    AnsiConsole.MarkupLine(
        "[yellow]Warning:[/] .env file not found. Ensure TMDB API credentials are set as environment variables.");
}

var accessToken = Environment.GetEnvironmentVariable("TMDB_ACCESS_TOKEN");
var apiKey = Environment.GetEnvironmentVariable("TMDB_API_KEY");

if (string.IsNullOrWhiteSpace(accessToken) && string.IsNullOrWhiteSpace(apiKey))
{
    AnsiConsole.MarkupLine(
        "[red]Error:[/] Set TMDB_API_KEY or TMDB_ACCESS_TOKEN in a .env file or as an environment variable.");
    return;
}

using var tmdb = new TmdbService(apiKey: apiKey, accessToken: accessToken);
var renamer = new MediaRenamerService(tmdb);

// Header
AnsiConsole.Write(
    new FigletText("Plex Renamer")
        .Centered()
        .Color(Color.DodgerBlue1));
AnsiConsole.Write(new Rule().RuleStyle("dim"));
AnsiConsole.WriteLine();

// Prompt: directory path
var path = AnsiConsole.Prompt(
    new TextPrompt<string>("Enter [green]directory path[/]:")
        .Validate(p =>
            Directory.Exists(p.Trim().Trim('"'))
                ? ValidationResult.Success()
                : ValidationResult.Error("[red]Directory does not exist[/]")));
path = path.Trim().Trim('"');

// Prompt: media type
var mediaType = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .Title("What type of [green]media[/]?")
        .HighlightStyle(new Style(Color.DodgerBlue1))
        .AddChoices("TV Series", "Movies"));

// Prompt: scope
var singleLabel = mediaType == "TV Series" ? "Single series" : "Single movie directory";
var batchLabel = mediaType == "TV Series"
    ? "Batch (folder of multiple series)"
    : "Batch (folder of multiple movies)";
var scope = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .Title("Directory [green]scope[/]?")
        .HighlightStyle(new Style(Color.DodgerBlue1))
        .AddChoices(singleLabel, batchLabel));
var batch = scope == batchLabel;

// Prompt: flatten (TV only)
var flatten = false;
if (mediaType == "TV Series")
{
    flatten = AnsiConsole.Confirm("Flatten directory structure?", defaultValue: false);
}

// Prompt: mode
var mode = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .Title("Select [green]mode[/]:")
        .HighlightStyle(new Style(Color.DodgerBlue1))
        .AddChoices("Rename files", "Confirm each rename", "Dry run (preview only)"));
var dryRun = mode == "Dry run (preview only)";
var confirmEach = mode == "Confirm each rename";

AnsiConsole.WriteLine();

// Disambiguation callback using Spectre selection prompts
renamer.OnDisambiguate = (prompt, options) =>
{
    var allChoices = options.Concat(["Skip"]).ToList();

    var selected = AnsiConsole.Prompt(
        new SelectionPrompt<int>()
            .Title(Markup.Escape(prompt))
            .HighlightStyle(new Style(Color.DodgerBlue1))
            .AddChoices(Enumerable.Range(0, allChoices.Count))
            .UseConverter(i => Markup.Escape(allChoices[i])));

    return selected < options.Count ? selected : -1;
};

// Plan operations
List<RenameOperation> operations = [];
var processedDirs = batch ? Directory.GetDirectories(path) : [path];

await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .SpinnerStyle(new Style(Color.DodgerBlue1))
    .StartAsync("Preparing...", async ctx =>
    {
        var progress = new Progress<string>(msg => ctx.Status(Markup.Escape(msg)));

        foreach (var dir in processedDirs)
        {
            if (mediaType == "TV Series")
                operations.AddRange(await renamer.PlanTvSeriesAsync(dir, flatten, progress));
            else if (batch)
                operations.AddRange(await renamer.PlanMovieDirectoryAsync(dir, progress));
            else
                operations.AddRange(await renamer.PlanMoviesAsync(dir, progress));
        }
    });

if (operations.Count == 0)
{
    AnsiConsole.MarkupLine("[yellow]No media files found in the specified directory.[/]");
    return;
}

// Display results table
var table = new Table()
    .Border(TableBorder.Rounded)
    .BorderStyle(new Style(Color.Grey))
    .Title("[bold]Rename Plan[/]")
    .AddColumn(new TableColumn("[bold]Status[/]").Centered())
    .AddColumn(new TableColumn("[bold]Original[/]"))
    .AddColumn(new TableColumn("[bold]New Name[/]"));

int renamedCount = 0, unknownCount = 0, skippedCount = 0;
var showGroups = operations.Select(o => o.Group).Where(g => g != null).Distinct().Count() > 1;
string? currentGroup = null;

foreach (var op in operations)
{
    if (showGroups && op.Group != currentGroup)
    {
        if (currentGroup != null)
            table.AddEmptyRow();
        table.AddRow($"[bold dodgerblue1]{Markup.Escape(op.Group ?? "")}[/]", "", "");
        currentGroup = op.Group;
    }

    var (statusIcon, style) = op.Action switch
    {
        RenameAction.Rename => ("\u2714 Rename", "green"),
        RenameAction.MoveToUnknown => ("? Unknown", "yellow"),
        RenameAction.Skip => ("\u2014 Skip", "dim"),
        _ => ("?", "red")
    };

    table.AddRow(
        $"[{style}]{Markup.Escape(statusIcon)}[/]",
        Markup.Escape(op.OriginalName),
        $"[{style}]{Markup.Escape(op.NewName)}[/]");

    switch (op.Action)
    {
        case RenameAction.Rename: renamedCount++; break;
        case RenameAction.MoveToUnknown: unknownCount++; break;
        case RenameAction.Skip: skippedCount++; break;
    }
}

AnsiConsole.WriteLine();
AnsiConsole.Write(table);
AnsiConsole.MarkupLine(
    $"\n[bold]Summary:[/] [green]{renamedCount} rename(s)[/], " +
    $"[yellow]{unknownCount} unknown[/], [dim]{skippedCount} skipped[/]");

// Execute or show dry-run notice
if (dryRun)
{
    AnsiConsole.WriteLine();
    AnsiConsole.Write(
        new Panel("[blue]DRY RUN[/] — No files were modified. Run again without dry run to apply changes.")
            .BorderStyle(new Style(Color.Blue))
            .Padding(1, 0));
}
else
{
    Func<RenameOperation, bool>? confirm = confirmEach
        ? op =>
        {
            var actionLabel = op.Action == RenameAction.Rename ? "Rename" : "Move to Unknown";
            return AnsiConsole.Confirm(
                $"[bold]{Markup.Escape(actionLabel)}:[/] {Markup.Escape(op.OriginalName)} \u2192 [green]{Markup.Escape(op.NewName)}[/]?",
                defaultValue: true);
        }
        : null;

    MediaRenamerService.ExecutePlan(operations, confirm);

    if (mediaType == "TV Series" && flatten)
    {
        foreach (var dir in processedDirs)
            MediaRenamerService.CleanEmptyDirectories(dir);
    }

    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[green]\u2714 All operations completed successfully.[/]");
}
