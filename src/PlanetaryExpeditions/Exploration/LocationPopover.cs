using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

internal enum LocationWorld { Mars, Phobos, Deimos }
internal readonly record struct HudRect(int X,int Y,int Width,int Height)
{
    public bool Contains(Vector2 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&p.X>=X&&p.X<X+Width&&p.Y>=Y&&p.Y<Y+Height;
}

/// <summary>One small, deterministic interaction; no scene commands or teleport destinations.</summary>
internal sealed class LocationPopover
{
    public const string Variable="PLANETARY_LOCATION_DETAILS";
    public bool Open {get;private set;}
    public MarsSite? Selected {get;private set;}
    private LocationWorld? world;
    public void Sync(LocationWorld? next)
    {
        if(world!=next || next is null) { Open=false;Selected=null; }
        world=next;
    }
    public bool Dismiss()
    {
        var was=Open;
        Open=false;Selected=null;
        return was;
    }
    public static bool Fits(int width,int height)=>width>=650&&height>=400;
    public static HudRect Badge(LocationWorld body,int width)=>new(width-231,7,222,body==LocationWorld.Mars?187:54);
    public static HudRect Card(LocationWorld body,int width,int height)=>body==LocationWorld.Mars ? new(9,7,Math.Min(920,width-250),Math.Min(620,height-14)) : new(width-379,67,370,Math.Min(190,height-74));
    public static Vector2? Pixels(Vector2 cursor,int windowWidth,int windowHeight,int width,int height)
        =>windowWidth>0&&windowHeight>0&&width>0&&height>0&&float.IsFinite(cursor.X)&&float.IsFinite(cursor.Y)
            ? new(cursor.X*width/windowWidth,cursor.Y*height/windowHeight) : null;
    public bool Click(LocationWorld? available,int width,int height,Vector2? point)
    {
        Sync(Fits(width,height)?available:null);
        if(world is not {} body || point is not {} p || !float.IsFinite(p.X)||!float.IsFinite(p.Y))return false;
        if(Badge(body,width).Contains(p)){Open=!Open;Selected=null;return true;}
        if(!Open)return false;
        if(!Card(body,width,height).Contains(p)){Open=false;Selected=null;}
        else if(body==LocationWorld.Mars&&MarsReferenceMap.For(width,height).Map.Contains(p))Selected=MarsReferenceMap.Pick(width,height,p,Selected);
        return true;
    }
}

internal sealed record LocationDetailsSample(LocationWorld World,int Width,int Height,bool Open,string Observer,
    MarsLocation? Location,int? East,int? North,int? Heading,int? RoverMetres,int? HeliMetres,MarsSite? Selected=null)
{
    public static LocationDetailsSample? Create(LocationWorld? body,int width,int height,bool open,MarsLocation? anchor,Vector3 position,
        Vector3 direction,string observer,Vector3? rover=null,Vector3? heli=null,MarsSite? selected=null)
    {
        if(body is not {} world||!LocationPopover.Fits(width,height)||world==LocationWorld.Mars&&(anchor is not {} a||!double.IsFinite(a.Latitude)||!double.IsFinite(a.Longitude)||Math.Abs(a.Latitude)>=90||a.Longitude<0||a.Longitude>=360))return null;
        if(!open&&world==LocationWorld.Mars)return null; // closed Mars globe is byte-for-byte unchanged
        if(!open)return new(world,width,height,false,"",null,null,null,null,null,null);
        var valid=float.IsFinite(position.X)&&float.IsFinite(position.Z)&&MathF.Abs(position.X)<1e7&&MathF.Abs(position.Z)<1e7;
        int? east=valid?(int)MathF.Round(position.X):null;
        int? north=valid?(int)MathF.Round(-position.Z):null;
        MarsLocation? location=world==LocationWorld.Mars&&valid?anchor!.Value.Offset(east!.Value,north!.Value):null;
        int? heading=float.IsFinite(direction.X)&&float.IsFinite(direction.Z)&&new Vector2(direction.X,direction.Z).LengthSquared()>1e-8f
            ?MarsLocation.Heading(direction):null;
        int? Range(Vector3? target)
        {
            if(world!=LocationWorld.Mars||!valid||target is not {} p)return null;
            var d=Vector2.Distance(new(position.X,position.Z),new(p.X,p.Z));
            return float.IsFinite(d)&&d<1e7?(int)MathF.Round(d):null;
        }
        return new(world,width,height,true,observer,location,east,north,heading,Range(rover),Range(heli),world==LocationWorld.Mars?selected:null);
    }

    // Source site names from docs/planetary-data-inventory-20261224.md and scenes/mars/jezero/control-points.json.
    // The independent site images are not a common validated local metric frame; no range or travel claim is given.
    internal string[] Lines(bool french=false)
    {
        var culture=CultureInfo.InvariantCulture;
        string Local()=>East is {} e&&North is {} n?string.Create(culture,$"Local E {e:+0;-0;0} m / N {n:+0;-0;0} m"):"Local coordinates unavailable";
        string HeadingText()=>Heading is {} h?string.Create(culture,$"Heading {h:D3}° ({Observer})"):$"Heading unavailable ({Observer})";
        string Range(string name,int? d)=>d is {} m?string.Create(culture,$"{name} ~{m} m"):$"{name}: not shown";
        if(french)
        {
            string LocalFr()=>East is {} e&&North is {} n?string.Create(culture,$"Local E {e:+0;-0;0} m / N {n:+0;-0;0} m"):"Coordonnées locales indisponibles";
            var mode=Observer switch{"Ingenuity simulated"=>"Ingenuity simulé","Perseverance simulated"=>"Perseverance simulé",_=>"vue"};
            string Cap()=>Heading is {} h?string.Create(culture,$"Cap {h:D3}° ({mode})"):$"Cap inconnu ({mode})";
            string RangeFr(string name,int? d)=>d is {} m?string.Create(culture,$"{name} ~{m} m"):$"{name} : non visible";
            if(World!=LocationWorld.Mars)
                return [World.ToString().ToUpperInvariant()+" / VUE LOCALE","Forme mesurée / station illustrative",LocalFr(),Cap(),
                    "Aucun lieu géoréférencé à cette station","Pas de latitude ou longitude martienne"];
            string coords=Location is {} locFr?string.Create(culture,$"Approx. {Math.Abs(locFr.Latitude):F5}°{(locFr.Latitude>=0?"N":"S")} / {locFr.Longitude:F5}°E"):"Coordonnées géographiques indisponibles";
            return ["MARS / JEZERO",coords,LocalFr(),Cap(),"SITES DE RÉFÉRENCE (non navigables)",
                "Région de Jezero / ancre du terrain","Bright Angel / Site NASA 53, Sol 1175",
                "Enchanted Lake / Site NASA 24, Sol 424","Modèles locaux (distance illustrative)",RangeFr("Perseverance",RoverMetres)+" | "+RangeFr("Ingenuity",HeliMetres)];
        }
        if(World!=LocationWorld.Mars)
            return [World.ToString().ToUpperInvariant()+" / LOCAL VIEW", "Measured body shape / illustrative station", Local(),
                HeadingText(),"No registered surface POIs at this station","No Mars latitude or longitude"];
        string coordinates=Location is {} loc?string.Create(culture,$"Approx. {Math.Abs(loc.Latitude):F5}°{(loc.Latitude>=0?"N":"S")} / {loc.Longitude:F5}°E"):"Geographic coordinates unavailable";
        return ["MARS / JEZERO",coordinates,Local(),HeadingText(),"REFERENCE SITES (not travel targets)",
            "Jezero landing region / terrain anchor","Bright Angel / NASA Site 53, Sol 1175",
            "Enchanted Lake / NASA Site 24, Sol 424",
            "Local models (illustrative, horizontal range)",Range("Perseverance",RoverMetres)+"  |  "+Range("Ingenuity",HeliMetres)];
    }
}

internal static class LocationDetailsOverlay
{
    private static readonly Vector3 Panel=new(.035f,.030f,.028f),Ink=new(.96f,.88f,.74f),Accent=new(.98f,.72f,.32f);
    public static Vertex[] Build(LocationDetailsSample sample,MarsTopography? topography=null)
    {
        if(RealText.Active is not {} font)return [];
        if(sample.World==LocationWorld.Mars&&sample.Open)return MarsReferenceOverlay.Build(sample,font,topography);
        var mesh=new List<Vertex>();
        if(sample.World!=LocationWorld.Mars)
        {
            var badge=LocationPopover.Badge(sample.World,sample.Width);
            Word(sample.World.ToString().ToUpperInvariant()+" / LOCAL",badge,17,15,Accent);
            Word(font.IsFrench?"Cliquer pour détails":"Click for details",badge,36,13,Ink);
            Box(badge,Panel);
        }
        if(sample.Open)
        {
            var card=LocationPopover.Card(sample.World,sample.Width,sample.Height);
            var lines=sample.Lines(font.IsFrench);
            for(int i=0;i<lines.Length;i++)
                Word(lines[i],card,12+18*i,i==0?15:13,i==0||i==4||i==8?Accent:Ink);
            Box(new(card.X,card.Y,3,card.Height),Accent);
            Box(card,Panel);
        }
        return [..mesh];
        void Word(string text,HudRect rect,int y,int size,Vector3 color)
        {
            var layout=font.Layout(text,size);
            if(layout.Missing!=0||layout.Width>rect.Width-20)throw new InvalidOperationException("Location details text does not fit the panel.");
            font.AddWheelWord(mesh,text,new Vector2(rect.X+10+layout.Width*.5f,rect.Y+y),color,Panel,size);
        }
        void Box(HudRect r,Vector3 color)=>Geometry.AddQuad(mesh,V(r.X,r.Y,color),V(r.X+r.Width,r.Y,color),V(r.X+r.Width,r.Y+r.Height,color),V(r.X,r.Y+r.Height,color));
        static Vertex V(int x,int y,Vector3 color)=>new(new(x,y,0),Vector3.Zero,color);
    }
}
