using System.Numerics;
using PlanetaryExpeditions;

internal static class TvHudCheck
{
    internal static void Run(RealText font,Action<bool,string> check)
    {
        var fr=font.IsFrench;
        check(TvHud.Enabled("1")&&!TvHud.Enabled(null)&&!TvHud.Enabled("0")&&!TvHud.Enabled("true"),"TV HUD exact opt-in");
        var sample=TvHudSample.Create(1280,720,TvHudWorld.Jezero,TvHudMode.Walk,new(3,23,-4),new(-1,0,0),20,Vector3.Zero);
        check(sample.Heading==270&&sample.Agl==3&&sample.RoverDistance==5,"TV HUD local heading, camera height, planar rover distance");
        check(TvHudSample.Create(1280,720,TvHudWorld.Phobos,TvHudMode.Walk,new(0,2,0),Vector3.UnitY,null,null) is {Heading:null,Elevation:90,Agl:null,RoverDistance:null},"TV HUD no invented heading, elevation or terrain distance");
        check(TvHud.Plan(sample with { Width=320,Height=240 },fr) is null,"TV HUD tiny viewport retains default overlay");
        var arrivals=new TvHudArrival();
        check(!arrivals.Observe(TvHudWorld.Jezero,0)&&arrivals.Observe(TvHudWorld.Phobos,1)&&arrivals.Observe(TvHudWorld.Phobos,5.99)&&!arrivals.Observe(TvHudWorld.Phobos,6)&&arrivals.Observe(TvHudWorld.Deimos,7)&&!arrivals.Observe(TvHudWorld.Jezero,8),"TV HUD moon arrival title lasts five seconds, same-world updates never extend it");
        foreach(var world in new[]{TvHudWorld.Phobos,TvHudWorld.Deimos})
        {
            var arrival=sample with {World=world,Arrival=true};
            var p=TvHud.Plan(arrival,fr)!;
            var title=world==TvHudWorld.Phobos?"PHOBOS":fr?"DÉIMOS":"DEIMOS";
            check(p.Arrival is {} banner&&banner.Y==TvHud.SafeInset&&banner.Y+banner.Height<p.Left.Y&&p.ArrivalRows[0]==title&&p.LeftRows[0].StartsWith(title)&&
                font.Layout(p.ArrivalRows[0],50) is {Missing:0} name&&name.Width<=banner.Width-24&&font.Layout(p.ArrivalRows[1],30) is {Missing:0} subtitle&&subtitle.Width<=banner.Width-24&&
                TvHud.Plan(arrival with {Arrival=false},fr)!.Arrival is null&&TvHud.Build(arrival).Length>TvHud.Build(arrival with {Arrival=false}).Length,
                $"TV HUD {title} {(fr?"FR":"EN")} large arrival title and permanent destination badge, no overlap");
        }
        foreach(var mode in Enum.GetValues<TvHudMode>())
        foreach(var world in Enum.GetValues<TvHudWorld>())
        {
            var candidate=sample with {World=world,Mode=mode,Agl=999999,RoverDistance=999999};
            var a=TvHud.Plan(candidate,fr,"999.99 km")!;
            var b=TvHud.Plan(candidate with {Width=3840,Height=2160},fr,"999.99 km")!;
            bool Fit(TvHud.Box box,string[] rows)=>rows.All(row=>font.Layout(row,20) is {Missing:0} layout&&layout.Width<=box.Width-24);
            check(a.Scale==1&&b.Scale==3&&a.Left==b.Left&&a.Right==b.Right&&a.Left.X>=TvHud.SafeInset&&a.Right.X+a.Right.Width<=1280-TvHud.SafeInset&&a.Left.Y+a.Left.Height<=720-TvHud.SafeInset&&a.Left.X+a.Left.Width+TvHud.Gap<=a.Right.X&&Fit(a.Left,a.LeftRows)&&Fit(a.Right,a.RightRows),$"TV HUD {mode}/{world} {(fr?"FR":"EN")} safe inset, min 20px at 720p, non-overlap");
        }
        var compact=TvHud.Plan(sample,fr)!;
        check(compact.Left.Width==439.5f&&compact.Left.Height==96&&compact.Right.Width==compact.Left.Width,"TV bottom panels reduce both dimensions by 25 percent");
        var plates=TvHud.BottomBackplates(sample);
        check(plates.Length==12&&plates.All(p=>p.Normal==Vector3.Zero&&p.Color==TvHud.Panel&&p.Position.Z==.52f),"TV translucent backplates are separate from opaque glyphs");
        check(TvNavSample.Project(Vector3.Zero,Matrix4x4.Identity)==new Vector2(.5f)&&TvNavSample.Project(new Vector3(2,0,0),Matrix4x4.Identity) is null,"AR world projection center and outside clip");
        var origin=new MarsLocation(18.4447,77.4508);var offset=origin.LocalOffsetTo(MarsLocation.JezeroSol91);
        check(Math.Abs(origin.Offset(offset.X,offset.Y).Latitude-MarsLocation.JezeroSol91.Latitude)<1e-7&&Math.Abs(origin.Offset(offset.X,offset.Y).Longitude-MarsLocation.JezeroSol91.Longitude)<1e-7,"AR destination geographic roundtrip");
        var nav=new TvNavSample(new Vector2(.5f,.4f),new Vector2(.5f,.5f),80,new Vector2(.5f,.6f),null,null);
        check(TvHud.Build(sample with {Navigation=nav}).Length>TvHud.Build(sample).Length,"AR overlay adds real glyphs and projected markers");
        var native720=TvHud.NativeGlyphs(sample with {Navigation=nav});
        var native4k=TvHud.NativeGlyphs(sample with {Width=3840,Height=2160,Navigation=nav});
        check(native720.Length>0&&native4k.Length>native720.Length&&native4k.Length<262144&&native4k.Any(p=>p.Position.Z>0&&p.Position.Z<1),$"native framebuffer font antialiasing: 720p {native720.Length} vs 4K {native4k.Length} coverage vertices");
        check(TvHud.NativeGlyphs(sample with {Width=3840,Height=2160,World=TvHudWorld.Phobos,Arrival=true}).Length<262144,"native 4K arrival vertex cap");
                var projection=Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/3,16f/9,.1f,1000);projection.M22=-projection.M22;
        var view=Matrix4x4.CreateLookTo(Vector3.Zero,-Vector3.UnitZ,Vector3.UnitY)*projection;
        var compass=TvCompassSample.Create(Vector3.Zero,view,-MathF.PI/4,3.21f)!.Value;
        check(compass.Heading==315&&compass.SpeedTenths==32&&compass.North is not null&&compass.South is null,"flight compass projects real world north and keeps body heading distinct from camera heading");
        var flightSample=sample with {Mode=TvHudMode.Flight,FlightCompass=compass};
        check(TvHud.Plan(flightSample,fr)!.LeftRows.Last().Contains("3.2 m/s")&&TvHud.Plan(flightSample,fr)!.LeftRows.Last().Contains("315"),"HUD measured flight speed and airframe heading");
        check(TvHud.NativeGlyphs(flightSample with {Width=3840,Height=2160}).Length<262144,"flight compass 4K vertex cap");
        var lo=TvHud.Build(sample);var hi=TvHud.Build(sample with {Width=3840,Height=2160});
        check(lo.Length>100&&lo.Length<131072&&lo.Length==hi.Length&&lo.Zip(hi).All(p=>p.First.Position*3==p.Second.Position&&p.First.Color==p.Second.Color),"TV HUD real glyph vertices scale exactly from 720p to 4K");
        check(lo.SequenceEqual(TvHud.Build(sample)),"TV HUD deterministic CPU mesh replay");
        check(TvHud.Plan(sample,fr)!.LeftRows.Last()==(fr?"Éclairage illustratif":"Illustrative lighting"),"TV HUD refuses fabricated solar clock");
        static float Luma(Vector3 v)=>Vector3.Dot(v,new(.2126f,.7152f,.0722f));
        check((Luma(TvHud.Ink)+.05f)/(Luma(TvHud.Panel)+.05f)>7&&(Luma(TvHud.Accent)+.05f)/(Luma(TvHud.Panel)+.05f)>7,"TV HUD high contrast in linear colors");
    }
}
