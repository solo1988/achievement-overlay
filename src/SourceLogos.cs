using System.Windows.Media;

namespace AchievementOverlay;

/// <summary>
/// Small badges for the Useful tiles. Drawn in the app so they stay sharp at any scale and never
/// wait on the network.
/// </summary>
public static class SourceLogos
{
    public static ImageSource? For(string? source)
    {
        if (string.IsNullOrEmpty(source))
            return null;
        if (source.Equals(LinkTemplates.MapGenie, StringComparison.OrdinalIgnoreCase))
            return Badge(Color.FromRgb(0x1F, 0xA3, 0x6A), "M12,4 C8,4 5,7.2 5,11.2 C5,16.5 12,24 12,24 C12,24 19,16.5 19,11.2 C19,7.2 16,4 12,4 Z M12,13.2 A2.2,2.2 0 1 1 12,8.8 A2.2,2.2 0 1 1 12,13.2 Z");
        if (source.Equals(LinkTemplates.MapMaster, StringComparison.OrdinalIgnoreCase))
            return Badge(Color.FromRgb(0x2F, 0x6F, 0xED), "M12,5 A7,7 0 1 0 12,19 A7,7 0 1 0 12,5 Z M12,8 L13.2,12 L12,11.2 L10.8,12 Z");
        if (source.Equals(LinkTemplates.PowerPyx, StringComparison.OrdinalIgnoreCase))
            return Badge(Color.FromRgb(0xE8, 0x5D, 0x04), "M13,4 L7,14 H12 L11,22 L17,12 H12 Z");
        if (source.Equals(LinkTemplates.StopGame, StringComparison.OrdinalIgnoreCase))
            return Badge(Color.FromRgb(0xE1, 0x1D, 0x2E), "M9,8 H15 A1,1 0 0 1 16,9 V15 A1,1 0 0 1 15,16 H9 A1,1 0 0 1 8,15 V9 A1,1 0 0 1 9,8 Z");
        if (source.Equals(LinkTemplates.Playground, StringComparison.OrdinalIgnoreCase))
            return Badge(Color.FromRgb(0x7C, 0x3A, 0xED), "M9,7 L18,12 L9,17 Z");
        return null;
    }

    private static ImageSource Badge(Color background, string mark)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(background),
            null,
            new RectangleGeometry(new System.Windows.Rect(0, 0, 24, 24), 6, 6)));
        group.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse(mark)));
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
