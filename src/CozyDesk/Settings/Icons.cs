using System.Windows.Media;
using CozyDesk.Core;

namespace CozyDesk.Settings;

/// <summary>Line icons on a 24 by 24 grid, in SVG path syntax.</summary>
static class Icons
{
    const string Petal = "M12,12 C8.6,9.6 8.8,5 11,3.2 L12,4.4 L13,3.2 C15.2,5 15.4,9.6 12,12 Z";

    public static Geometry For(Weather weather) => weather switch
    {
        Weather.Snow => Geometry.Parse("M12,2 V22 M3.3,7 L20.7,17 M3.3,17 L20.7,7 M9.5,4 L12,6.5 L14.5,4 M9.5,20 L12,17.5 L14.5,20 M3.6,10.4 L7.2,9.3 L6.4,5.7 M20.4,13.6 L16.8,14.7 L17.6,18.3 M6.4,18.3 L7.2,14.7 L3.6,13.6 M17.6,5.7 L16.8,9.3 L20.4,10.4"),
        Weather.Sakura => Blossom(),
        Weather.Autumn => Geometry.Parse("M12,2 L14,6 L16,5 L15.3,10.5 L18.5,7.5 L19.3,9.5 L22,9 L20.7,12 L22,13.4 L17.4,17 L18,19 L12,18 L6,19 L6.6,17 L2,13.4 L3.3,12 L2,9 L4.7,9.5 L5.5,7.5 L8.7,10.5 L8,5 L10,6 Z M12,11 V22.5"),
        Weather.Rain => Geometry.Parse("M7,14.5 A4.4,4.4 0 0 1 7.3,5.8 A5.6,5.6 0 0 1 17.9,7.2 A3.7,3.7 0 0 1 17.5,14.5 Z M8.5,17.5 L7,21.5 M13,17.5 L11.5,21.5 M17.5,17.5 L16,21.5"),
        _ => Geometry.Parse("M10,10.5 m-3,0 a3,3 0 1 0 6,0 a3,3 0 1 0 -6,0 M10,3.5 V4.5 M10,16.5 V17.5 M3,10.5 H4 M16,10.5 H17 M5.1,5.6 L5.8,6.3 M14.9,5.6 L14.2,6.3 M5.1,15.4 L5.8,14.7 M18.5,17.5 m-1.6,0 a1.6,1.6 0 1 0 3.2,0 a1.6,1.6 0 1 0 -3.2,0 M19.5,4.5 m-0.9,0 a0.9,0.9 0 1 0 1.8,0 a0.9,0.9 0 1 0 -1.8,0"),
    };

    static Geometry Blossom()
    {
        var flower = new GeometryGroup();
        for (int i = 0; i < 5; i++)
        {
            var petal = Geometry.Parse(Petal).Clone();
            petal.Transform = new RotateTransform(72 * i, 12, 12.4);
            flower.Children.Add(petal);
        }
        return flower;
    }
}
