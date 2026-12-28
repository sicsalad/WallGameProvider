namespace EasyWall.Lidar;

/// <summary>A megjelenítés független szín- és láthatósági szabályai.
/// A hozzárendelés a példányhoz kötődik, nem a szűrő típusához.</summary>
internal static class LidarSonarPresentation
{
    private static readonly string[] Palette =
    [
        "#FFBF62", "#F98CCE", "#B6A2FF", "#57FDA9", "#F5E677", "#FF7777",
        "#58E7E4", "#A9E66F", "#FF9B80", "#D5B8FF", "#F4A6F0", "#FFFFFF"
    ];

    public static bool IsColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && Uri.IsHexDigit(color[1]) && Uri.IsHexDigit(color[2]) && Uri.IsHexDigit(color[3])
        && Uri.IsHexDigit(color[4]) && Uri.IsHexDigit(color[5]) && Uri.IsHexDigit(color[6]);

    public static bool IsVisible(LidarConfiguredFilter filter, int index, int count) =>
        filter.ShowSonarPoints ?? (index == count - 1);

    /// <summary>A már beállított színeket megtartjuk; új példánynak szabad palettaszínt adunk.</summary>
    public static void EnsureColors(IReadOnlyList<ILidarPointFilter> chain)
    {
        var filters = chain.OfType<LidarConfiguredFilter>().ToArray();
        var used = new HashSet<string>(filters.Select(f=>f.SonarColor).Where(IsColor).Select(c=>c!),StringComparer.OrdinalIgnoreCase);
        int next=0;
        foreach (var filter in filters)
        {
            if (IsColor(filter.SonarColor)) continue;
            var color=Palette.FirstOrDefault(c=>!used.Contains(c));
            // Sok, esetleg azonos típusú szűrő esetén további színek generálása.
            while (color is null)
            {
                int value=unchecked(++next * (int)0x9E3779B9u);
                color=$"#{(0x60 + (int)((uint)(value >> 16) % 160)):X2}{(0x60 + (int)((uint)(value >> 8) % 160)):X2}{(0x60 + (int)((uint)value % 160)):X2}";
                if (used.Contains(color)) color=null;
            }
            used.Add(color);
            filter.Edit(()=>filter.SonarColor=color);
        }
    }
}
