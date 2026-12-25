using PlanetaryExpeditions;
internal static class MoonSkyMissionCheck
{
    internal static void Run(Action<string,bool,string> check,string path,string shapeRoot)
    {
        var sky=MoonSky.Load(path);
        check("both sampled moons above geometric horizon",sky.Moons.All(m=>m.Elevation>10 && m.LitFraction>.2),sky.Utc.ToString("O"));
        check("sampled Sun below horizon",sky.SunElevation<0,sky.SunElevation.ToString());
        var geometry=MeasuredMoonShapes.Build(shapeRoot,sky);
        check("actual measured shape geometry",geometry.Length>100&&geometry.All(v=>float.IsFinite(v.Position.X)&&float.IsFinite(v.Position.Y)&&float.IsFinite(v.Position.Z)),geometry.Length.ToString()+" vertices");
        foreach(var m in sky.Moons)
            check("sampled target unit direction "+m.Id,Math.Abs(m.Direction.Length()-1)<1e-6&&m.Direction.Y>0,m.Elevation.ToString());
        check("repeat measured shapes",geometry.SequenceEqual(MeasuredMoonShapes.Build(shapeRoot,sky)),"exact CPU geometry replay");
    }
}
