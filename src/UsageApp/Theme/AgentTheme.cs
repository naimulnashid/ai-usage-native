using UsageCore;
using UsageCore.Model;
using Windows.UI;

namespace UsageApp.Theme;

/// <summary>
/// What the app adds to Onyx's theme: each agent's accent, and the models'
/// own shades. Every other colour is Onyx's (<see cref="OnyxTheme"/>).
/// </summary>
/// <remarks>
/// <para><b>Each agent is a scope with its own accent</b> (Onyx rulebook: ui,
/// "Foundations" 3): Claude Code's terracotta, Codex's green, Antigravity's
/// blue, the vendors' own colours, and violet for All agents.
/// <see cref="Apply"/> hands Onyx the agent's six accent roles and heat ramp,
/// so every Onyx brush that reads the accent follows the agent.</para>
/// <para><b>Model shades are data</b>, stored as their dark palette hex, so
/// they cannot follow the theme on their own: <see cref="ModelColor"/> swaps
/// each for its light twin (<see cref="UsageCore.View.ModelColors.Themed"/>).</para>
/// </remarks>
public static class AgentTheme
{
    private static readonly Dictionary<ProviderId, OnyxScopeAccent> Scopes = [];

    public static ProviderMeta Meta { get; private set; } = Providers.Claude;

    /// <summary>Sets the theme and the agent together. UI thread only.</summary>
    public static void Apply(bool light, ProviderMeta meta)
    {
        Meta = meta;
        SetModelSettings(UsageCore.Config.ModelSettings.LoadForView(meta.Id));
        if (!Scopes.TryGetValue(meta.Id, out var scope))
            Scopes[meta.Id] = scope = new OnyxScopeAccent(Colors(meta, light: false), Colors(meta, light: true));
        OnyxTheme.Apply(light, scope);
    }

    /// <summary>The agent's accent in a theme, as drawn on its own page.</summary>
    public static Color AccentOf(ProviderMeta meta, bool light) => Hex(light ? meta.AccentLight : meta.Accent);

    private static OnyxScopeColors Colors(ProviderMeta meta, bool light)
    {
        // Claude Code's terracotta tints were tuned first; the cooler accents
        // need a little more alpha to read the same on black. Tints sit on
        // white in the light theme, where a smaller share reads.
        var cool = meta.Id != ProviderId.Claude;
        var accent = AccentOf(meta, light);
        return new OnyxScopeColors(
            Accent: accent,
            Bright: Hex(light ? meta.AccentBrightLight : meta.AccentBright),
            Fill: OnyxTheme.WithAlpha(accent, light ? 0.14 : cool ? 0.24 : 0.22),
            OnAccent: OnyxTheme.From(OnyxPalette.For(!light).Text),
            Dim: OnyxTheme.WithAlpha(accent, light ? 0.08 : cool ? 0.15 : 0.14),
            Glow: OnyxTheme.WithAlpha(accent, light ? 0.30 : cool ? 0.34 : 0.32),
            Heat: [.. (light ? meta.HeatRampLight : meta.HeatRamp).Select(Hex)]);
    }

    private static Color Hex(string hex) => OnyxTheme.Parse(hex) ?? throw new FormatException(hex);

    private static IReadOnlyDictionary<string, string>? _modelColors;

    /// <summary>
    /// The user's chosen shades and names for the current agent, from the Model
    /// prices table. Set with the agent, and again after either is saved; the
    /// page is rebuilt after both, so every swatch and band picks it up.
    /// </summary>
    public static void SetModelSettings(UsageCore.Config.ModelSettingsData settings)
    {
        _modelColors = settings.Colors;
        UsageCore.View.Format.ModelNames = settings.Names;
    }

    /// <summary>A model's shade: darker means more expensive. See ModelColors.</summary>
    public static Microsoft.UI.Xaml.Media.SolidColorBrush ModelBrush(string model) => new(ModelColor(model));

    public static Color ModelColor(string model) => Hex(ModelHex(model));

    /// <summary>A model's shade as "#RRGGBB", for a chart that takes a thing's own colour as hex.</summary>
    public static string ModelHex(string model) =>
        UsageCore.View.ModelColors.Themed(UsageCore.View.ModelColors.Hex(model, _modelColors), OnyxTheme.IsLight);

    /// <summary>An agent's accent as "#RRGGBB" in the current theme.</summary>
    public static string AgentHex(ProviderMeta meta) => OnyxTheme.IsLight ? meta.AccentLight : meta.Accent;

    /// <summary>A stored palette shade as the current theme draws it.</summary>
    public static Color PaletteShade(string hex) => Hex(UsageCore.View.ModelColors.Themed(hex, OnyxTheme.IsLight));

    /// <summary>A stored "#RRGGBB" (a project's colour) as a colour.</summary>
    public static Color Stored(string hex) => Hex(hex);
}
