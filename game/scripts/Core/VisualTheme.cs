using System.Text.Json;
using DealershipTycoon.Sim.Content;
using Godot;
using FileAccess = Godot.FileAccess;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// The map's palette, from <c>res://data/visual_theme.json</c> (ported from the Gemini Edition). Renderer-only:
/// the sim never sees it. Missing entries fall back to the content's placeholder colors, so new floors
/// and objects still draw before anyone picks a color for them.
/// </summary>
public sealed class VisualTheme
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public Color GridLine { get; private init; } = new(0, 0, 0, 0.14f);
    public Color StallLine { get; private init; } = Color.FromHtml("#F2D16B");
    public Color ShowroomStallLine { get; private init; } = Colors.Gold;
    public Color LotBoundary { get; private init; } = new(0.95f, 0.82f, 0.42f, 0.7f);
    public Color Wall { get; private init; } = Color.FromHtml("#2B2F36");
    public Color Door { get; private init; } = Color.FromHtml("#A86C3E");
    public Color Window { get; private init; } = Color.FromHtml("#98D7F2");

    private readonly Dictionary<string, Color> _floors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Color> _objectCategories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _objectTags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Color> _roomTints = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Color> _roles = new(StringComparer.Ordinal);

    public static VisualTheme Load(string path = "res://data/visual_theme.json")
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            GD.PushWarning($"Visual theme '{path}' not found; using placeholder colors.");
            return new VisualTheme();
        }

        var raw = JsonSerializer.Deserialize<ThemeFile>(file.GetAsText(), JsonOptions) ?? new ThemeFile();
        var edges = raw.EdgeColors ?? [];
        var theme = new VisualTheme
        {
            GridLine = Parse(raw.GridLineColor, new Color(0, 0, 0, 0.14f)),
            StallLine = Parse(raw.StallLineColor, Color.FromHtml("#F2D16B")),
            ShowroomStallLine = Parse(raw.ShowroomStallLineColor, Colors.Gold),
            LotBoundary = Parse(raw.LotBoundaryColor, new Color(0.95f, 0.82f, 0.42f, 0.7f)),
            Wall = Parse(edges.GetValueOrDefault("wall"), Color.FromHtml("#2B2F36")),
            Door = Parse(edges.GetValueOrDefault("door"), Color.FromHtml("#A86C3E")),
            Window = Parse(edges.GetValueOrDefault("window"), Color.FromHtml("#98D7F2")),
        };

        Copy(raw.FloorColors, theme._floors);
        Copy(raw.ObjectCategoryColors, theme._objectCategories);
        Copy(raw.RoomTints, theme._roomTints);
        Copy(raw.RoleColors, theme._roles);
        foreach (var (id, tag) in raw.ObjectTags ?? [])
        {
            theme._objectTags[id] = tag;
        }

        return theme;
    }

    public Color Floor(FloorTypeDef floor) =>
        _floors.TryGetValue(floor.Id, out var c) ? c : Color.FromHtml(floor.PlaceholderColor);

    public Color Object(ObjectDef def) =>
        _objectCategories.TryGetValue(def.Category, out var c) ? c : Color.FromHtml(def.PlaceholderColor);

    /// <summary>The short label printed on an object ("" for none); defaults to the first word, upper case.</summary>
    public string ObjectTag(ObjectDef def) =>
        _objectTags.TryGetValue(def.Id, out var tag) ? tag : def.Name.Split(' ')[0].ToUpperInvariant();

    public Color RoomTint(string? roomTypeId) =>
        roomTypeId is not null && _roomTints.TryGetValue(roomTypeId, out var c) ? c : new Color(1, 1, 1, 0.06f);

    public Color Role(string role, Color fallback) => _roles.TryGetValue(role, out var c) ? c : fallback;

    private static void Copy(Dictionary<string, string>? source, Dictionary<string, Color> target)
    {
        foreach (var (key, hex) in source ?? [])
        {
            target[key] = Parse(hex, Colors.Magenta);
        }
    }

    private static Color Parse(string? html, Color fallback) =>
        !string.IsNullOrWhiteSpace(html) && Color.HtmlIsValid(html) ? Color.FromHtml(html) : fallback;

    private sealed class ThemeFile
    {
        public string? GridLineColor { get; init; }
        public string? StallLineColor { get; init; }
        public string? ShowroomStallLineColor { get; init; }
        public string? LotBoundaryColor { get; init; }
        public Dictionary<string, string>? FloorColors { get; init; }
        public Dictionary<string, string>? EdgeColors { get; init; }
        public Dictionary<string, string>? ObjectCategoryColors { get; init; }
        public Dictionary<string, string>? ObjectTags { get; init; }
        public Dictionary<string, string>? RoomTints { get; init; }
        public Dictionary<string, string>? RoleColors { get; init; }
    }
}
