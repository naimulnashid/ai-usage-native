using UsageCore.Config;
using UsageCore.History;
using UsageCore.Model;
using UsageCore.Parsing;
using static UsageCore.Tests.Fixtures;

namespace UsageCore.Tests;

/// <summary>Merges and display names set from the Projects page.</summary>
public class ProjectSettingsTests
{
    private const string Cwd = @"C:\Users\you\Projects\My App";
    private const string OtherCwd = @"C:\Users\you\Projects\my-app-native";
    private static readonly string Dir = ClaudeParser.EncodeProjectDir(Cwd);
    private static readonly string OtherDir = ClaudeParser.EncodeProjectDir(OtherCwd);

    [Fact]
    public void TheReadmesExampleConfigFilesLoad_WithEveryValueTheyShow()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "config-examples");
        var settings = AppConfig.LoadSettings(dir);
        Assert.Equal(1, settings.LocalUtcOffsetHours);
        Assert.Equal(WeekStart.Sunday, settings.WeekStartsOn);
        Assert.Equal(45, settings.MaxIdleGapMinutes);
        Assert.Equal(12, settings.ProjectDonutSlices);

        // The ids in the example are what both parsers make of those folders.
        var oldId = ClaudeParser.EncodeProjectDir(@"C:\Users\you\Projects\old-name");
        var newId = ClaudeParser.EncodeProjectDir(@"C:\Users\you\Projects\new-name");
        Assert.Equal(oldId, CodexParser.ProjectIdFromCwd(@"C:\Users\you\Projects\old-name"));
        using var tmp = new TempDir();
        foreach (var provider in new[] { ProviderId.Claude, ProviderId.Codex })
        {
            // One example serves both: codex-projects.json has the same shape.
            File.Copy(Path.Combine(dir, "projects.json"), tmp.Combine(AppConfig.ProjectsFileName(provider)));
            var projects = AppConfig.LoadProjectConfig(provider, tmp.Path);
            Assert.Equal(newId, Assert.Single(projects.Merge, kv => kv.Key == oldId).Value);
            Assert.Equal("My App", projects.DisplayNames[newId]);
            Assert.Single(projects.Merge);
        }
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("7.6", 8)]
    [InlineData("1", 1)]
    [InlineData("0", AppConfig.DefaultProjectDonutSlices)]
    [InlineData("-3", AppConfig.DefaultProjectDonutSlices)]
    [InlineData("\"twelve\"", AppConfig.DefaultProjectDonutSlices)]
    [InlineData("1e9", 1000)]
    public void ProjectDonutSlices_TakesAWholeCountOfAtLeastOne_ElseTheDefault(string value, int expected)
    {
        using var tmp = new TempDir();
        File.WriteAllText(tmp.Combine("settings.json"), $"{{ \"projectDonutSlices\": {value} }}");
        Assert.Equal(expected, AppConfig.LoadSettings(tmp.Path).ProjectDonutSlices);
    }

    [Fact]
    public void SaveSettings_KeepsTheUsersOwnKeysAndNotes_AndChangesOnlyItsFour()
    {
        using var tmp = new TempDir();
        File.WriteAllText(tmp.Combine("settings.json"), """
            {
              // a comment, which JSON with comments allows
              "_comment": "the user's note",
              "localUtcOffsetHours": 6,
              "_weekStartsOn": "monday, sunday or saturday",
              "weekStartsOn": "monday",
              "suspiciousOutputTokens": 7,
            }
            """);

        AppConfig.SaveSettings(null, WeekStart.Saturday, 45, 12, tmp.Path);

        var text = File.ReadAllText(tmp.Combine("settings.json"));
        Assert.Contains("\"_comment\": \"the user's note\"", text);
        Assert.Contains("\"_weekStartsOn\"", text);
        Assert.False(AppConfig.PinsUtcOffset(tmp.Path));
        var loaded = AppConfig.LoadSettings(tmp.Path);
        Assert.Equal(WeekStart.Saturday, loaded.WeekStartsOn);
        Assert.Equal(45, loaded.MaxIdleGapMinutes);
        Assert.Equal(12, loaded.ProjectDonutSlices);
        Assert.Equal(7, loaded.SuspiciousOutputTokens);

        AppConfig.SaveSettings(5.5, WeekStart.Monday, 30, 9, tmp.Path);
        Assert.True(AppConfig.PinsUtcOffset(tmp.Path));
        Assert.Equal(5.5, AppConfig.LoadSettings(tmp.Path).LocalUtcOffsetHours);
    }

    [Fact]
    public void SaveSettings_LeavesAFileThatIsNotAnObjectAlone()
    {
        using var tmp = new TempDir();
        File.WriteAllText(tmp.Combine("settings.json"), "[1, 2]");
        Assert.Throws<InvalidOperationException>(() => AppConfig.SaveSettings(null, WeekStart.Monday, 30, 9, tmp.Path));
        Assert.Equal("[1, 2]", File.ReadAllText(tmp.Combine("settings.json")));
    }

    [Fact]
    public void SavesANameAndAMerge_ReadsThemBack_AndClearsThem()
    {
        using var tmp = new TempDir();
        ProjectSettings.SaveName(ProviderId.Claude, Dir, "  My App  ", tmp.Path);
        ProjectSettings.SaveMerge(ProviderId.Claude, OtherDir, Dir, tmp.Path, configDir: tmp.Path);

        var loaded = ProjectSettings.Load(ProviderId.Claude, tmp.Path);
        Assert.Equal("My App", loaded.DisplayNames[Dir]);
        Assert.Equal(Dir, loaded.Merge[OtherDir]);
        // The other agent has a file of its own.
        Assert.Empty(ProjectSettings.Load(ProviderId.Codex, tmp.Path).Merge);

        ProjectSettings.SaveName(ProviderId.Claude, Dir, null, tmp.Path);
        ProjectSettings.SaveMerge(ProviderId.Claude, OtherDir, null, tmp.Path, configDir: tmp.Path);
        loaded = ProjectSettings.Load(ProviderId.Claude, tmp.Path);
        Assert.Empty(loaded.DisplayNames);
        Assert.Empty(loaded.Merge);
    }

    [Fact]
    public void ABlankNameClearsIt_AndABadOneIsRefused()
    {
        using var tmp = new TempDir();
        ProjectSettings.SaveName(ProviderId.Claude, Dir, "Mine", tmp.Path);
        ProjectSettings.SaveName(ProviderId.Claude, Dir, "   ", tmp.Path);
        Assert.Empty(ProjectSettings.Load(ProviderId.Claude, tmp.Path).DisplayNames);

        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveName(ProviderId.Claude, Dir, "two\nlines", tmp.Path));
        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveName(ProviderId.Claude, Dir, new string('x', ProjectSettings.MaxNameLength + 1), tmp.Path));
        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveName(ProviderId.Claude, "_comment", "x", tmp.Path));
    }

    [Fact]
    public void RefusesAMergeThatComesBackRoundToItsSource_IncludingThroughProjectsJson()
    {
        using var tmp = new TempDir();
        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveMerge(ProviderId.Claude, Dir, Dir, tmp.Path, configDir: tmp.Path));

        ProjectSettings.SaveMerge(ProviderId.Claude, OtherDir, Dir, tmp.Path, configDir: tmp.Path);
        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveMerge(ProviderId.Claude, Dir, OtherDir, tmp.Path, configDir: tmp.Path));

        // A rule in the hand-written file counts too.
        File.WriteAllText(Path.Combine(tmp.Path, "projects.json"), $$"""{ "merge": { "c": "{{Dir}}" } }""");
        Assert.Throws<ArgumentException>(() => ProjectSettings.SaveMerge(ProviderId.Claude, Dir, "c", tmp.Path, configDir: tmp.Path));
        Assert.Equal(Dir, ProjectSettings.Load(ProviderId.Claude, tmp.Path).Merge[OtherDir]);
    }

    [Fact]
    public void TheAppsEntryWinsOverProjectsJson_KeyByKey()
    {
        var file = new ProjectConfig(
            new Dictionary<string, string> { ["a"] = "b", ["x"] = "y" },
            new Dictionary<string, string> { ["b"] = "From file", ["y"] = "Kept" });
        var app = new ProjectConfig(
            new Dictionary<string, string> { ["a"] = "c" },
            new Dictionary<string, string> { ["b"] = "From app" });
        var combined = ProjectSettings.Combine(file, app);
        Assert.Equal("c", combined.Merge["a"]);
        Assert.Equal("y", combined.Merge["x"]);
        Assert.Equal("From app", combined.DisplayNames["b"]);
        Assert.Equal("Kept", combined.DisplayNames["y"]);
    }

    [Fact]
    public void FailsSoftOnACorruptFile()
    {
        using var tmp = new TempDir();
        File.WriteAllText(ProjectSettings.PathFor(ProviderId.Claude, tmp.Path), "{ not json");
        var loaded = ProjectSettings.Load(ProviderId.Claude, tmp.Path);
        Assert.Empty(loaded.Merge);
        Assert.Empty(loaded.DisplayNames);
    }

    /// <summary>
    /// A merge has to reach the days whose transcripts are gone, or the source
    /// would stay on the list holding just its oldest history.
    /// </summary>
    [Fact]
    public void AMergeAndANameReachArchivedDaysWhoseTranscriptsAreGone()
    {
        using var tmp = new TempDir();
        WriteLines(tmp.Combine(Dir, "s1.jsonl"), Assistant("2026-08-01T10:00:00Z", "msg_a", output: 1_000_000, cwd: Cwd));
        WriteLines(tmp.Combine(OtherDir, "s2.jsonl"), Assistant("2026-08-01T11:00:00Z", "msg_b", output: 2_000_000, cwd: OtherCwd));
        var before = ClaudeParser.Parse(Options(tmp.Path));
        var history = HistoryArchive.Merge(new HistoryFile(), before, Now);
        Assert.Equal(2, before.Projects.Count);

        // Both transcripts are deleted, then the two are merged and renamed.
        Directory.Delete(tmp.Combine(Dir), recursive: true);
        Directory.Delete(tmp.Combine(OtherDir), recursive: true);
        var projects = new ProjectConfig(
            new Dictionary<string, string> { [OtherDir] = Dir },
            new Dictionary<string, string> { [Dir] = "Renamed" });
        var empty = ClaudeParser.Parse(Options(tmp.Path, projects: projects));
        var report = HistoryArchive.Apply(empty, HistoryArchive.Merge(history, empty, Now), Now.ToUnixTimeMilliseconds(), projectConfig: projects);

        var project = Assert.Single(report.Projects);
        Assert.Equal(Dir, project.Id);
        Assert.Equal("Renamed", project.Name);
        Assert.Equal([OtherDir], project.MergedFrom);
        Assert.Equal(before.Global.Combined.CostUsd, project.Combined.CostUsd, 9);
        Assert.Equal(before.Global.Combined.CostUsd, report.Global.Combined.CostUsd, 9);
        Assert.Equal(2, project.Combined.Messages);
    }
}
