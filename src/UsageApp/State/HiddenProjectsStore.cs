using System.Text.Json;
using System.Text.Json.Nodes;
using UsageCore;
using UsageCore.Model;
using UsageCore.View;

namespace UsageApp.State;

/// <summary>
/// Projects hidden from the Projects page, one file per agent.
/// </summary>
/// <remarks>
/// <b>A view preference, never a filter on the data.</b> A hidden project still
/// counts in every total, chart and share; the donut sums it into its remainder
/// slice rather than naming or dropping it. Ids only.
/// </remarks>
public sealed class HiddenProjectsStore
{
    private readonly Dictionary<ProviderId, HashSet<string>> _hidden = [];

    public IReadOnlySet<string> For(ProviderId provider)
    {
        try
        {
            return Known(provider);
        }
        catch (IOException)
        {
            // Not kept: the next look reads the file again.
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Throws when the file cannot be read: a save must not take that for "none hidden".</summary>
    private HashSet<string> Known(ProviderId provider)
    {
        if (!_hidden.TryGetValue(provider, out var set)) _hidden[provider] = set = Load(provider);
        return set;
    }

    private static HashSet<string> Load(ProviderId provider)
    {
        var file = AppPaths.HiddenProjectsFile(provider);
        try
        {
            if (SettingsFile.Read(file) is not { } text) return new(StringComparer.Ordinal);
            using var doc = JsonDocument.Parse(text);
            // Valid JSON of another shape ([], null, a number) holds no ids either.
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("hidden", out var list)
                || list.ValueKind != JsonValueKind.Array) return new(StringComparer.Ordinal);
            return list.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 and <= 512 })
                .Select(e => e.GetString()!)
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new(StringComparer.Ordinal);
        }
    }

    /// <summary>Hides or shows a project, and saves. Throws with a readable message on failure.</summary>
    public void Set(ProviderId provider, string projectId, bool hidden)
    {
        var set = new HashSet<string>(Known(provider), StringComparer.Ordinal);
        if (hidden) set.Add(projectId);
        else set.Remove(projectId);

        var file = AppPaths.HiddenProjectsFile(provider);
        var body = new JsonObject { ["hidden"] = new JsonArray([.. set.Order(StringComparer.Ordinal).Select(id => JsonValue.Create(id))]) };
        SettingsFile.Write(file, body.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        _hidden[provider] = set;
    }
}
