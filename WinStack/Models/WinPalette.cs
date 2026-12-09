namespace WinStack.Models;

public static class WinPalette
{
    public static IReadOnlyList<(string Name, string Hex)> Colors { get; } =
        Array.AsReadOnly([
            ("Red", "#f87171"),
            ("Orange", "#fb923c"),
            ("Amber", "#fbbf24"),
            ("Yellow", "#fde047"),
            ("Lime", "#a3e635"),
            ("Green", "#4ade80"),
            ("Teal", "#2dd4bf"),
            ("Cyan", "#22d3ee"),
            ("Blue", "#60a5fa"),
            ("Indigo", "#818cf8"),
            ("Purple", "#c084fc"),
            ("Pink", "#f472b6"),
        ]);

    public const string DefaultHex = "#263b30";

    public static string? GetHex(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit)
            ? color.ToLowerInvariant()
            : Colors.FirstOrDefault(preset => preset.Name == color).Hex;

    public static string? TileStyle(string? color) =>
        GetHex(color) is { } hex ? $"--win-color: {hex}" : null;
}
