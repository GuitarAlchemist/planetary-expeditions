using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Geographic coordinates in the terrain's local east/north metre frame; small-distance spherical approximation.</summary>
internal readonly record struct MarsLocation(double Latitude, double Longitude)
{
    public const double Radius = 3_396_190;
    public MarsLocation Offset(double east, double north)
    {
        var latitude = Latitude + north / Radius * 180 / Math.PI;
        var longitude = Longitude + east / (Radius * Math.Cos(Latitude * Math.PI / 180)) * 180 / Math.PI;
        return new(latitude, longitude is >= 0 and < 360 ? longitude : (longitude % 360 + 360) % 360);
    }

    public static readonly MarsLocation JezeroSol91 = new(18.44388017, 77.45220705);
    public Vector2 LocalOffsetTo(MarsLocation destination) => new(
        (float)(Math.IEEERemainder(destination.Longitude-Longitude,360)*Math.PI/180*Radius*Math.Cos(Latitude*Math.PI/180)),
        (float)((destination.Latitude-Latitude)*Math.PI/180*Radius));
    // Fixed orthographic view at 90 E, on the equator; visible hemisphere only.
    public Vector2? Project()
    {
        double lat = Latitude * Math.PI / 180, lon = (Longitude - 90) * Math.PI / 180;
        if (Math.Cos(lat) * Math.Cos(lon) < -1e-10) return null;
        return new((float)(Math.Cos(lat) * Math.Sin(lon)), (float)-Math.Sin(lat));
    }

    public static int Heading(Vector3 heading) =>
        ((int)Math.Round(Math.Atan2(heading.X, -heading.Z) * 180 / Math.PI) % 360 + 360) % 360;
}

internal readonly record struct MarsHudSample(int Width, int Height, MarsLocation Anchor, int East, int North, int Heading, bool Flight)
{
    public const string EnabledVariable = "PLANETARY_MARS_GLOBE_HUD";
    public MarsLocation Location => Anchor.Offset(East, North);
    public static MarsHudSample? Create(int width, int height, MarsLocation? anchor, Vector3 position, Vector3 heading, bool flight, bool obscured)
    {
        if (obscured || anchor is not { } origin || width < 650 || height < 400) return null;
        // Integer metres and degrees are sufficient for the HUD; no unbounded per-pose cache.
        return new(width, height, origin, (int)Math.Round(position.X), (int)Math.Round(-position.Z), MarsLocation.Heading(heading), flight);
    }
}
