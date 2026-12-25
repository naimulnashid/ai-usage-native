using System.Text.Json;
using UsageCore.Model;
using UsageCore.Parsing;
using static UsageCore.Parsing.AntigravityFormat;
using static UsageCore.Tests.Fixtures;

namespace UsageCore.Tests;

/// <summary>The cache may only ever save time: every report must equal one that read every file.</summary>
public class TranscriptCacheTests
{
    private const string Cwd = @"C:\Users\you\Projects\My App";
    private static readonly string Dir = ClaudeParser.EncodeProjectDir(Cwd);
    private static readonly DateTimeOffset T0 = new(2026, 8, 1, 10, 0, 0, TimeSpan.Zero);

    private static ParseOptions With(string root, string? cache, Func<DateTimeOffset>? now = null) => new()
    {
        Root = root,
        Pricing = Pricing(),
        Settings = Settings(),
        ProjectConfig = Config.ProjectConfig.None,
        Now = now ?? (() => Now),
        CacheFile = cache,
    };

    private static string Json(UsageReport report) => JsonSerializer.Serialize(report);

    /// <summary>Parses with the cache and without, says they agree, and returns the report.</summary>
    private static UsageReport Same(Func<ParseOptions, UsageReport> parse, string root, string cache)
    {
        var cached = parse(With(root, cache));
        Assert.Equal(Json(parse(With(root, null))), Json(cached));
        return cached;
    }

    private static string Claude(TempDir tmp)
    {
        var root = tmp.Combine("projects");
        WriteLines(Path.Combine(root, Dir, "s1.jsonl"),
            Plain("2026-08-01T10:00:00Z", Cwd),
            Assistant("2026-08-01T10:01:00Z", "msg_a", input: 100, output: 2, cacheRead: 7, cacheWrite5m: 5, cacheWrite1h: 3, cwd: Cwd),
            Assistant("2026-08-01T10:02:00Z", "msg_a", input: 100, output: 20, cwd: Cwd),
            "not json",
            Plain("2026-08-01T09:59:00Z"));
        WriteLines(Path.Combine(root, Dir, "s1", "subagents", "agent-1.jsonl"), Assistant("2026-08-01T10:03:00Z", "msg_b", output: 9, model: "cheap-model"));
        WriteLines(Path.Combine(root, Dir + "-copy", "s2.jsonl"), Assistant("2026-08-01T10:02:00Z", "msg_a", input: 100, output: 20, cwd: Cwd));
        return root;
    }

    [Fact]
    public void AnUnchangedFileIsNotReadAgain()
    {
        using var tmp = new TempDir();
        var root = Claude(tmp);
        var cache = tmp.Combine("cache", "claude.bin");
        var first = Same(ClaudeParser.Parse, root, cache);

        // Held so that nothing can read it: only the cache can answer now.
        using var held = new FileStream(Path.Combine(root, Dir, "s1.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None);
        var second = ClaudeParser.Parse(With(root, cache));
        Assert.Equal(0, second.Diagnostics.FilesFailed);
        Assert.Equal(Json(first), Json(second));
    }

    [Fact]
    public void AFileStillOpenInItsWriterIsReadAgainAfterEveryLine()
    {
        using var tmp = new TempDir();
        var root = Claude(tmp);
        var cache = tmp.Combine("cache", "claude.bin");
        Same(ClaudeParser.Parse, root, cache);

        // As an agent writes it: one handle, appended to and flushed, never closed.
        using var live = new FileStream(Path.Combine(root, Dir, "s1.jsonl"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        for (var n = 1; n <= 3; n++)
        {
            live.Write(JsonSerializer.SerializeToUtf8Bytes(Assistant($"2026-08-01T11:0{n}:00Z", $"msg_live{n}", output: 100)));
            live.WriteByte((byte)'\n');
            live.Flush();
            Assert.Equal(29 + 100 * n, Same(ClaudeParser.Parse, root, cache).Global.Combined.Output);
        }
    }

    [Fact]
    public void ChangedAddedAndDeletedFilesAllShow()
    {
        using var tmp = new TempDir();
        var root = Claude(tmp);
        var cache = tmp.Combine("cache", "claude.bin");
        Same(ClaudeParser.Parse, root, cache);

        WriteLines(Path.Combine(root, "Other", "s3.jsonl"), Assistant("2026-08-02T10:00:00Z", "msg_c", output: 50));
        Assert.Equal(79, Same(ClaudeParser.Parse, root, cache).Global.Combined.Output);

        File.Delete(Path.Combine(root, "Other", "s3.jsonl"));
        Assert.Equal(29, Same(ClaudeParser.Parse, root, cache).Global.Combined.Output);

        // Same size, other content: the last write tells them apart.
        var s1 = Path.Combine(root, Dir, "s1.jsonl");
        File.WriteAllText(s1, File.ReadAllText(s1).Replace("\"output_tokens\":20", "\"output_tokens\":30"));
        File.SetLastWriteTimeUtc(s1, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(39, Same(ClaudeParser.Parse, root, cache).Global.Combined.Output);
    }

    [Fact]
    public void PricesAndMergesAreNeverCached()
    {
        using var tmp = new TempDir();
        var root = Claude(tmp);
        var cache = tmp.Combine("cache", "claude.bin");
        var before = ClaudeParser.Parse(With(root, cache)).Global.Combined.CostUsd;
        var dearer = new PricingConfig { Models = new Dictionary<string, ModelRate>(StringComparer.Ordinal) { ["test-model"] = new(100, 125, 200, 10, 500) } };
        var after = ClaudeParser.Parse(new ParseOptions
        {
            Root = root, Pricing = dearer, Settings = Settings(), Now = () => Now, CacheFile = cache,
            ProjectConfig = new Config.ProjectConfig(new Dictionary<string, string> { [Dir] = "Renamed" }, new Dictionary<string, string>()),
        });
        Assert.True(after.Global.Combined.CostUsd > before * 5);
        Assert.Contains(after.Projects, p => p.Id == "Renamed");
    }

    [Fact]
    public void ADamagedCacheIsIgnoredAndReplaced()
    {
        using var tmp = new TempDir();
        var root = Claude(tmp);
        var cache = tmp.Combine("cache", "claude.bin");
        Same(ClaudeParser.Parse, root, cache);
        var good = File.ReadAllBytes(cache);
        byte[] flipped = [.. good];
        flipped[good.Length / 2] ^= 0xFF;
        foreach (byte[] bad in new[] { [], [1, 2, 3], good[..(good.Length / 2)], flipped })
        {
            File.WriteAllBytes(cache, bad);
            Same(ClaudeParser.Parse, root, cache);
            Assert.Equal(good, File.ReadAllBytes(cache));
        }
        Assert.Single(Directory.GetFiles(tmp.Combine("cache")));
    }

    [Fact]
    public void ATimestampImplausibleOnlyForNowIsLookedAtAgain()
    {
        using var tmp = new TempDir();
        var root = tmp.Combine("projects");
        WriteLines(Path.Combine(root, Dir, "s1.jsonl"), Assistant("2029-01-01T10:00:00Z", "msg_a", output: 5));
        var cache = tmp.Combine("cache", "claude.bin");
        Assert.Equal(1, ClaudeParser.Parse(With(root, cache)).Diagnostics.ImplausibleTimestamps);
        var later = ClaudeParser.Parse(With(root, cache, () => new DateTimeOffset(2029, 2, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal("2029-01-01", later.Daily.Single().Date);
    }

    [Fact]
    public void AnAntigravityChatIsReadAgainWhileItsLogHoldsAnything()
    {
        using var tmp = new TempDir();
        var db = tmp.Combine("antigravity", "conversations", "00000000-0000-0000-0000-0000000000a1.db");
        WriteConversation(db, @"C:\Users\you\projects\my-app", T0, [new(T0, "test-model", null, 100, 10, 30, 4), new(T0.AddMinutes(1), "test-model", null, 200, 20, 0, 0)]);
        var cache = tmp.Combine("cache", "antigravity.bin");
        Same(AntigravityParser.Parse, tmp.Path, cache);
        Assert.Equal(2, Same(AntigravityParser.Parse, tmp.Path, cache).Global.Combined.Messages);

        // A live chat: the log grows, the database file itself stays as it was.
        using var live = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=false");
        live.Open();
        void Run(string sql)
        {
            using var cmd = live.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        Run("PRAGMA journal_mode=WAL");
        Same(AntigravityParser.Parse, tmp.Path, cache);
        Run("PRAGMA wal_autocheckpoint=0");
        Run("DELETE FROM gen_metadata WHERE idx = (SELECT max(idx) FROM gen_metadata)");
        Run("DELETE FROM steps WHERE idx = (SELECT max(idx) FROM steps)");
        Assert.True(new FileInfo(db + "-wal").Length > 0);
        Assert.Equal(1, Same(AntigravityParser.Parse, tmp.Path, cache).Global.Combined.Messages);
    }
}
