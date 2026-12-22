using System.Reflection;
using System.Text.Json;
using UsageCore.Model;
using UsageCore.Parsing;

namespace UsageCore.Config;

/// <summary>Merge rules and display names for one agent's projects.</summary>
public sealed record ProjectConfig(
    IReadOnlyDictionary<string, string> Merge,
    IReadOnlyDictionary<string, string> DisplayNames)
{
    public static ProjectConfig None { get; } =
        new(new Dictionary<string, string>(), new Dictionary<string, string>());
}

/// <summary>
/// Loads the rate cards, settings and project overrides. Every loader fails
/// soft: an unreadable file means the default, never an exception.
/// </summary>
public static class AppConfig
{
    public static string PricingFileName(ProviderId provider) =>
        Providers.Get(provider).FilePrefix + "pricing.json";

    public static string ProjectsFileName(ProviderId provider) =>
        Providers.Get(provider).FilePrefix + "projects.json";

    /// <summary>
    /// The agent's rate card: an override in the config folder when there is a
    /// readable one, else the card built into the app.
    /// </summary>
    /// <remarks>
    /// A missing card surfaces every model as UNPRICED - never as free. One card
    /// per agent: the two vendors' prices move independently.
    /// </remarks>
    public static PricingConfig LoadPricing(ProviderId provider, string? configDir = null)
    {
        var name = PricingFileName(provider);
        var overridePath = Path.Combine(configDir ?? AppPaths.ConfigDir, name);
        if (File.Exists(overridePath))
        {
            try
            {
                var parsed = ParsePricing(File.ReadAllText(overridePath), overridePath);
                if (parsed is not null) return parsed;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"UsageCore.{name}");
        if (stream is null) return new PricingConfig();
        using var reader = new StreamReader(stream);
        return ParsePricing(reader.ReadToEnd(), "built-in") ?? new PricingConfig();
    }

    /// <summary>Reads a rate card. Null when it is not one at all.</summary>
    public static PricingConfig? ParsePricing(string json, string source)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (!Guards.TryObject(root, "models", out var models)) return null;

            var rates = new Dictionary<string, ModelRate>(StringComparer.Ordinal);
            var changes = new Dictionary<string, List<DatedRate>>(StringComparer.Ordinal);
            foreach (var model in models.EnumerateObject())
            {
                if (model.Name.StartsWith('_') || model.Value.ValueKind != JsonValueKind.Object) continue;
                rates[model.Name] = new ModelRate(
                    Rate(model.Value, "input"),
                    Rate(model.Value, "cacheWrite5m"),
                    Rate(model.Value, "cacheWrite1h"),
                    Rate(model.Value, "cacheRead"),
                    Rate(model.Value, "output"),
                    LongContext(model.Value));
                if (Changes(model.Value, rates[model.Name]) is { Count: > 0 } later) changes[model.Name] = later;
            }

            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            if (Guards.TryObject(root, "aliases", out var aliasObj))
            {
                foreach (var alias in aliasObj.EnumerateObject())
                {
                    if (!alias.Name.StartsWith('_') && alias.Value.ValueKind == JsonValueKind.String && alias.Value.GetString() is { Length: > 0 } target)
                    {
                        aliases[alias.Name] = target;
                    }
                }
            }

            return new PricingConfig
            {
                Currency = Guards.StringField(root, "currency") ?? "USD",
                LastVerified = Guards.StringField(root, "lastVerified"),
                Models = rates,
                Changes = changes,
                Aliases = aliases,
                Source = source,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A model's long-context tier, or null. A tier that is incomplete or would
    /// LOWER a price is ignored rather than guessed at.
    /// </summary>
    private static LongContextRule? LongContext(JsonElement model)
    {
        if (!Guards.TryObject(model, "longContext", out var tier)) return null;
        var above = Rate(tier, "aboveInputTokens");
        var input = Rate(tier, "inputMultiplier");
        var output = Rate(tier, "outputMultiplier");
        return above > 0 && input >= 1 && output >= 1 ? new LongContextRule((long)above, input, output) : null;
    }

    /// <summary>
    /// A model's <c>changes</c>: later rates, each from a day on. One names only
    /// what changed, and the rest (the long-context tier included) carries over
    /// from the rate before it. An entry with no valid date is ignored.
    /// </summary>
    private static List<DatedRate> Changes(JsonElement model, ModelRate first)
    {
        var result = new List<DatedRate>();
        if (!model.TryGetProperty("changes", out var list) || list.ValueKind != JsonValueKind.Array) return result;
        var entries = list.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object)
            .Select(e => (Entry: e, From: Guards.StringField(e, "from")))
            .Where(e => e.From is not null && DateOnly.TryParseExact(e.From, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
            .OrderBy(e => e.From, StringComparer.Ordinal);
        var rate = first;
        foreach (var (entry, from) in entries)
        {
            double Or(string name, double before) =>
                entry.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= 0 ? d : before;
            rate = new ModelRate(
                Or("input", rate.Input), Or("cacheWrite5m", rate.CacheWrite5m), Or("cacheWrite1h", rate.CacheWrite1h),
                Or("cacheRead", rate.CacheRead), Or("output", rate.Output), LongContext(entry) ?? rate.LongContext);
            result.Add(new DatedRate(from!, rate));
        }
        return result;
    }

    private static double Rate(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= 0
            ? d
            : 0;

    /// <summary>Named slices in the Projects page's donut, and rows in its legend, before Others.</summary>
    public const int DefaultProjectDonutSlices = 9;

    /// <summary>A cap only so <c>slices + 1</c> cannot overflow; any real project count fits under it.</summary>
    private const int MaxProjectDonutSlices = 1000;

    /// <summary>
    /// Defaults for a fresh install. The day offset follows the machine's
    /// CURRENT UTC offset, read once per parse - so in a daylight-saving zone a
    /// few hours around each switch can land a day off unless it is pinned.
    /// </summary>
    public static Settings DefaultSettings() => new(
        LocalUtcOffsetHours: TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow).TotalHours,
        WeekStartsOn: WeekStart.Monday,
        MaxIdleGapMinutes: 30,
        SuspiciousOutputTokens: 5,
        SuspiciousContextTokens: 1000);

    /// <summary><c>settings.json</c>. Every key optional; a missing or invalid one takes its default.</summary>
    public static Settings LoadSettings(string? configDir = null)
    {
        var defaults = DefaultSettings();
        var file = Path.Combine(configDir ?? AppPaths.ConfigDir, "settings.json");
        if (!File.Exists(file)) return defaults;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return defaults;

            double Num(string name, double fallback) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : fallback;

            var weekStart = Guards.StringField(root, "weekStartsOn")?.ToLowerInvariant() switch
            {
                "sunday" => WeekStart.Sunday,
                "saturday" => WeekStart.Saturday,
                "monday" => WeekStart.Monday,
                _ => defaults.WeekStartsOn,
            };

            // Below one there would be no slice to name, so it reads as a typo, not a choice.
            var slices = Num("projectDonutSlices", defaults.ProjectDonutSlices);
            var donutSlices = slices >= 1 ? (int)Math.Min(Math.Round(slices), MaxProjectDonutSlices) : defaults.ProjectDonutSlices;

            return new Settings(
                Num("localUtcOffsetHours", defaults.LocalUtcOffsetHours),
                weekStart,
                Num("maxIdleGapMinutes", defaults.MaxIdleGapMinutes),
                Num("suspiciousOutputTokens", defaults.SuspiciousOutputTokens),
                Num("suspiciousContextTokens", defaults.SuspiciousContextTokens),
                donutSlices);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return defaults;
        }
    }

    /// <summary>
    /// Writes the four values the app's Settings dialog edits into
    /// <c>settings.json</c>. The file is the user's own, documented with
    /// <c>_</c> keys, so every other key is kept, in its order; only these four
    /// change. <paramref name="localUtcOffsetHours"/> null removes the key, so
    /// the day boundary follows this PC's offset again. Unreadable JSON is not
    /// written over: the dialog says so instead.
    /// </summary>
    public static void SaveSettings(double? localUtcOffsetHours, WeekStart weekStartsOn, double maxIdleGapMinutes, int projectDonutSlices, string? configDir = null)
    {
        var dir = configDir ?? AppPaths.ConfigDir;
        var file = Path.Combine(dir, "settings.json");
        System.Text.Json.Nodes.JsonObject root;
        if (File.Exists(file))
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            root = node as System.Text.Json.Nodes.JsonObject ?? throw new InvalidOperationException("settings.json does not hold a JSON object, so it was left as it is.");
        }
        else root = [];

        if (localUtcOffsetHours is { } offset) root["localUtcOffsetHours"] = offset;
        else root.Remove("localUtcOffsetHours");
        root["weekStartsOn"] = weekStartsOn.ToString().ToLowerInvariant();
        root["maxIdleGapMinutes"] = maxIdleGapMinutes;
        root["projectDonutSlices"] = Math.Clamp(projectDonutSlices, 1, MaxProjectDonutSlices);

        Directory.CreateDirectory(dir);
        var temp = file + ".tmp";
        // Relaxed escaping: the notes are prose, and "you're" must not come back as "you\u0027re".
        File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        File.Move(temp, file, overwrite: true);
    }

    /// <summary>Whether <c>settings.json</c> pins the day boundary, rather than following this PC.</summary>
    public static bool PinsUtcOffset(string? configDir = null)
    {
        var file = Path.Combine(configDir ?? AppPaths.ConfigDir, "settings.json");
        if (!File.Exists(file)) return false;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("localUtcOffsetHours", out var v) && v.ValueKind == JsonValueKind.Number;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// <c>projects.json</c> / <c>codex-projects.json</c>. Agents key projects by
    /// working directory, so renaming or moving a folder splits a project's
    /// history in two; <c>merge</c> stitches it back. Keys starting with <c>_</c>
    /// are documentation.
    /// </summary>
    public static ProjectConfig LoadProjectConfig(ProviderId provider, string? configDir = null)
    {
        var file = Path.Combine(configDir ?? AppPaths.ConfigDir, ProjectsFileName(provider));
        if (!File.Exists(file)) return ProjectConfig.None;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return new ProjectConfig(Clean(doc.RootElement, "merge"), Clean(doc.RootElement, "displayNames"));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return ProjectConfig.None;
        }

        static Dictionary<string, string> Clean(JsonElement root, string name)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!Guards.TryObject(root, name, out var obj)) return result;
            foreach (var property in obj.EnumerateObject())
            {
                if (property.Name.StartsWith('_')) continue;
                if (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is { Length: > 0 } value)
                {
                    result[property.Name] = value;
                }
            }
            return result;
        }
    }

    /// <summary>
    /// Follows a merge chain (A to B to C lands on C), with a cycle guard so a
    /// config mistake degrades to "no merge" rather than hanging the parse. A
    /// cycle is reported once, members sorted, so <c>a -> b -> a</c> reads the
    /// same whichever end it was reached from.
    /// </summary>
    public static string ResolveProjectId(string id, IReadOnlyDictionary<string, string> merge, List<string> warnings)
    {
        var seen = new List<string> { id };
        var current = id;
        while (merge.TryGetValue(current, out var next))
        {
            if (seen.Contains(next))
            {
                var cycle = string.Join(" -> ", seen.Append(next).Distinct().Order(StringComparer.Ordinal).Select(m => $"\"{m}\""));
                var warning = $"Ignored a cycle in your project merge rules: {cycle}.";
                if (!warnings.Contains(warning)) warnings.Add(warning);
                return id;
            }
            seen.Add(next);
            current = next;
        }
        return current;
    }

    /// <summary>The rate for a model, following one hop of aliases.</summary>
    /// <param name="date">
    /// The day the tokens were used, as a day key: the app's own day, which can
    /// be a few hours off the vendor's. An undated bucket takes the first rate.
    /// Required, so no caller can price a day without saying which.
    /// </param>
    public static ModelRate? GetRate(PricingConfig pricing, string model, string date)
    {
        if (CardKey(pricing, model) is not { } key) return null;
        var rate = pricing.Models[key];
        if (!Dates.IsDayKey(date) || !pricing.Changes.TryGetValue(key, out var changes)) return rate;
        foreach (var change in changes)
        {
            if (string.CompareOrdinal(change.From, date) > 0) break;
            rate = change.Rate;
        }
        return rate;
    }

    /// <summary>The card entry that prices a model: its own, else its alias's. Null when unpriced.</summary>
    public static string? CardKey(PricingConfig pricing, string model) =>
        pricing.Models.ContainsKey(model) ? model
        : pricing.Aliases.TryGetValue(model, out var target) && pricing.Models.ContainsKey(target) ? target
        : null;

    /// <summary>
    /// USD for one set of buckets; 0 when unpriced (callers flag that rather
    /// than treating it as free). Reasoning is absent on purpose: it is already
    /// inside output and would be billed twice.
    /// </summary>
    /// <remarks>
    /// The long-context subset is inside the buckets too, so it is not priced
    /// again in full: it adds only the tier's surcharge, the multiplier less one.
    /// With no tier on the rate it adds nothing.
    /// </remarks>
    public static double CostOf(in TokenCounts tokens, ModelRate? rate)
    {
        if (rate is null) return 0;
        var cost = Priced(tokens.Priced, rate);
        if (rate.LongContext is { } rule && tokens.LongContext is { } longTokens)
        {
            var output = longTokens.Output * rate.Output;
            cost += (rule.InputMultiplier - 1) * (Priced(longTokens, rate) - output);
            cost += (rule.OutputMultiplier - 1) * output;
        }
        return cost / 1_000_000d;
    }

    /// <summary>The five buckets times their rates, in USD x 1e6.</summary>
    private static double Priced(in PricedTokens tokens, ModelRate rate) =>
        tokens.Input * rate.Input
        + tokens.CacheWrite5m * rate.CacheWrite5m
        + tokens.CacheWrite1h * rate.CacheWrite1h
        + tokens.CacheRead * rate.CacheRead
        + tokens.Output * rate.Output;
}
