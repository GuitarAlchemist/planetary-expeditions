using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

internal enum MarsSite { Jezero, EnchantedLake, TurquoiseBay, BrightAngel }
internal sealed record MarsReference(MarsSite Id,string Name,MarsLocation Place,string Station,int Sol,string CheckedDate,bool IsWaypoint);

/// <summary>North-up schematic reference chart, not a map of reconstructed terrain or a route planner.</summary>
internal static class MarsReferenceMap
{
    // Exact source anchors, not outcrop coordinates. Sources and checked date are recorded in the HUD documentation.
    public static readonly IReadOnlyList<MarsReference> Sites=Array.AsReadOnly<MarsReference>(
    [
        new(MarsSite.Jezero,"Jezero",new(18.44462715,77.45088572),"Sol 13 waypoint",13,"2026-12-20",true),
        new(MarsSite.EnchantedLake,"Enchanted Lake",new(18.450566324,77.401422188),"SITE24 anchor",424,"2026-12-24",false),
        new(MarsSite.TurquoiseBay,"Turquoise Bay",new(18.48871464,77.34704342),"RMC 46_0 waypoint",933,"2026-12-25",true),
        new(MarsSite.BrightAngel,"Bright Angel",new(18.495206299,77.303912826),"SITE53 anchor",1175,"2026-12-24",false),
    ]);
    private static readonly MarsLocation Origin=Sites[0].Place;
    // Fixed regional chart in local approximate Mars metres. No invented contour or route.
    private const float West=-9300,East=1400,South=-900,North=4100;
    internal readonly record struct Projection(HudRect Map,Vector2 Center,float PixelsPerMetre)
    {
        public MarsLocation LocationAt(Vector2 pixel)=>Origin.Offset((pixel.X-Center.X)/PixelsPerMetre+(West+East)/2, -(pixel.Y-Center.Y)/PixelsPerMetre+(South+North)/2);
        public Vector2? Point(MarsLocation place)
        {
            if(!double.IsFinite(place.Latitude)||!double.IsFinite(place.Longitude)||Math.Abs(place.Latitude)>90)return null;
            var metres=Local(place);
            if(metres.X<West||metres.X>East||metres.Y<South||metres.Y>North)return null;
            return Center+new Vector2(metres.X-(West+East)/2,-(metres.Y-(South+North)/2))*PixelsPerMetre;
        }
    }

    public static Vector2 Local(MarsLocation place)
    {
        double lon=Math.IEEERemainder(place.Longitude-Origin.Longitude,360);
        return new((float)(lon*Math.PI/180*MarsLocation.Radius*Math.Cos(Origin.Latitude*Math.PI/180)),
            (float)((place.Latitude-Origin.Latitude)*Math.PI/180*MarsLocation.Radius));
    }

    public static Projection For(int width,int height)
    {
        var card=LocationPopover.Card(LocationWorld.Mars,width,height);
        var viewport=new HudRect(card.X+10,card.Y+35,card.Width-20,card.Height-158);
        var scale=MathF.Min((viewport.Width-30)/(East-West),(viewport.Height-34)/(North-South));
        return new(viewport,new(viewport.X+viewport.Width*.5f,viewport.Y+viewport.Height*.5f),scale);
    }

    internal readonly record struct ObserverMark(Vector2 Exact,Vector2 Icon)
    {
        public bool Displaced=>Exact!=Icon;
    }
    public static ObserverMark? ObserverAt(Projection chart,MarsLocation location)
    {
        if(chart.Point(location) is not {} exact)return null;
        if(!Sites.Any(site=>chart.Point(site.Place) is {} p&&Vector2.DistanceSquared(exact,p)<14*14))return new(exact,exact);
        // At regional scale the simulated observer can coincide with the rover's old reference position.
        // Keep the reference pin readable: the observer's icon gets a leader to its exact chart point.
        var shifted=exact+new Vector2(exact.X<chart.Map.X+chart.Map.Width-40?26:-26,exact.Y>chart.Map.Y+30?-24:24);
        return new(exact,shifted);
    }
    public static MarsSite? Pick(int width,int height,Vector2 point)
    {
        if(!LocationPopover.Fits(width,height))return null;
        var projection=For(width,height);
        if(!projection.Map.Contains(point))return null;
        var candidates=Sites.Select(p=>(p.Id,Distance:projection.Point(p.Place) is {} at?Vector2.DistanceSquared(at,point):float.PositiveInfinity))
            .Where(p=>p.Distance<=12*12).OrderBy(p=>p.Distance).ThenBy(p=>p.Id).ToArray();
        return candidates.Length==0?null:candidates[0].Id;
    }

    public static MarsReference? Find(MarsSite? id)=>Sites.FirstOrDefault(site=>site.Id==id);
}

internal static class MarsReferenceOverlay
{
    private static readonly Vector3 Field=new(.075f,.042f,.028f),Grid=new(.18f,.10f,.06f),Panel=new(.035f,.030f,.028f),
        Ink=new(.96f,.88f,.74f),Accent=new(.98f,.72f,.32f),Waypoint=new(.80f,.85f,.93f),Anchor=new(.91f,.55f,.24f),Observer=new(.48f,.91f,.83f);
    public static Vertex[] Build(LocationDetailsSample sample,RealText font,MarsTopography? topography=null)
    {
        var mesh=new List<Vertex>();
        bool fr=font.IsFrench;
        var card=LocationPopover.Card(LocationWorld.Mars,sample.Width,sample.Height);
        var chart=MarsReferenceMap.For(sample.Width,sample.Height);
        var map=chart.Map;
        var relief=topography?.Mesh(chart);
        var bottom=map.Y+map.Height;
        var selected=MarsReferenceMap.Find(sample.Selected);
        Word(fr?"JEZERO / CARTE DE RÉFÉRENCE":"JEZERO / REFERENCE MAP",new(card.X+11,card.Y+16),15,Accent,Panel);
        // Draw labels in front of markers and map background; the app's unlit path uses first equal-depth fragment.
        foreach(var site in MarsReferenceMap.Sites)
        {
            var at=chart.Point(site.Place)!.Value;
            int dy=site.Id is MarsSite.BrightAngel or MarsSite.EnchantedLake?-14:14;
            var size=11;
            var layout=font.Layout(site.Name,size);
            var left=Math.Clamp(at.X-layout.Width/2f,map.X+3,map.X+map.Width-layout.Width-3);
            Word(site.Name,new(left,at.Y+dy),size,site.Id==sample.Selected?Accent:Ink,Field);
            var colour=site.IsWaypoint?Waypoint:Anchor;
            if(site.IsWaypoint) Circle(at,5,colour,Field);
            else { Diamond(at,5,colour); }
            if(site.Id==sample.Selected) Circle(at,10,Accent,Field,outlineOnly:true);
        }
        if(sample.Location is {} location&&MarsReferenceMap.ObserverAt(chart,location) is {} mark)
        {
            var observer=mark.Icon;
            var heading=(sample.Heading??0)*MathF.PI/180;
            Vector2 up=new(MathF.Sin(heading),-MathF.Cos(heading)), side=new(-up.Y,up.X);
            if(sample.Heading.HasValue)Triangle(observer+up*8,observer-up*4+side*5,observer-up*4-side*5,Observer);
            else Circle(observer,5,Observer,Field);
            Circle(observer,10,Observer,Field,outlineOnly:true);
            if(mark.Displaced)Line(mark.Exact,mark.Icon,Observer,1);
        }
        var north=new Vector2(map.X+map.Width-16,map.Y+16);
        Word("N",new(north.X-4,north.Y-2),12,Accent,Field);
        Triangle(north+new Vector2(0,8),north+new Vector2(-3,15),north+new Vector2(3,15),Accent);
        var scale=chart.PixelsPerMetre*2000;
        Word("2 km",new(map.X+10,bottom-18),11,Ink,Field);
        Line(new(map.X+10,bottom-8),new(map.X+10+scale,bottom-8),Ink,1);
        Line(new(map.X+10,bottom-11),new(map.X+10,bottom-5),Ink,1);
        Line(new(map.X+10+scale,bottom-11),new(map.X+10+scale,bottom-5),Ink,1);
        if(topography is not null)
            Word(topography.HasContours?(fr?$"USGS CTX 20 m / courbes {topography.ContourInterval} m":$"USGS CTX 20 m / contours {topography.ContourInterval} m"):(fr?"USGS CTX 20 m / relief":"USGS CTX 20 m / hillshade"),new(map.X+10,map.Y+13),11,Ink,Field);
        // Grid at actual metric spacing. No invented route lines.
        for(var x=chart.Center.X;x<map.X+map.Width;x+=scale)Line(new(x,map.Y),new(x,bottom),Grid,.5f);
        for(var x=chart.Center.X-scale;x>map.X;x-=scale)Line(new(x,map.Y),new(x,bottom),Grid,.5f);
        for(var y=chart.Center.Y;y<bottom;y+=scale)Line(new(map.X,y),new(map.X+map.Width,y),Grid,.5f);
        for(var y=chart.Center.Y-scale;y>map.Y;y-=scale)Line(new(map.X,y),new(map.X+map.Width,y),Grid,.5f);
        if(relief is not null)mesh.AddRange(relief);
        Box(map,Field);

        string[] details;
        if(selected is {} chosen)
        {
            details=[chosen.Name+" / "+chosen.Station,
                string.Create(CultureInfo.InvariantCulture,$"{chosen.Place.Latitude:F5}°N  {chosen.Place.Longitude:F5}°E   Sol {chosen.Sol}"),
                (chosen.IsWaypoint?(fr?"NASA / passage du rover":"NASA / rover waypoint"):(fr?"NASA / ancre de reconstruction":"NASA / reconstruction anchor"))+"  "+chosen.CheckedDate,
                fr?"Position de référence, pas l'affleurement":"Reference position, not the outcrop",
                fr?"Non navigable - aucun téléport":"Not navigable - no teleport"];
        }
        else
        {
            var pin=sample.Location is {} current&&chart.Point(current) is not null;
            details=[fr?"Sélectionner un repère":"Select a map marker",
                sample.Location is {} loc?string.Create(CultureInfo.InvariantCulture,$"Approx. {Math.Abs(loc.Latitude):F5}°{(loc.Latitude>=0?"N":"S")} / {loc.Longitude:F5}°E"):(fr?"Coordonnées inconnues":"Location unavailable"),
                pin?(fr?"Repère vert : observateur (simulé)":"Green marker: observer (simulated)"):(fr?"Observateur hors carte":"Observer outside chart"),
                (fr?"Cap":"Heading")+" "+(sample.Heading is {} h?$"{h:D3}°":"–"),
                (fr?"Simulés locaux : rover ":"Local simulated: rover ")+(sample.RoverMetres is {} r?$"~{r} m":"–")+(fr?" / hélico ":" / heli ")+(sample.HeliMetres is {} helicopter?$"~{helicopter} m":"–")];
        }
        for(int i=0;i<details.Length;i++) Word(details[i],new(card.X+11,bottom+12+17*i),i==0?14:12,i==0?Accent:Ink,Panel);
        Word(fr?"Diamant : ancre | Cercle : passage | Flèche : vue":"Diamond: anchor | Circle: waypoint | Arrow: view",new(card.X+11,card.Y+card.Height-16),11,Accent,Panel);
        Box(new(card.X,card.Y,3,card.Height),Accent);
        Box(card,Panel);
        return [..mesh];

        void Word(string text,Vector2 left,int size,Vector3 colour,Vector3 background)
        {
            var layout=font.Layout(text,size);
            if(layout.Missing!=0||layout.Width>card.Width-20)throw new InvalidOperationException("Map label does not fit.");
            font.AddWheelWord(mesh,text,left+new Vector2(layout.Width*.5f,0),colour,background,size);
        }
        void Box(HudRect r,Vector3 color)=>Quad(new(r.X,r.Y),new(r.X+r.Width,r.Y),new(r.X+r.Width,r.Y+r.Height),new(r.X,r.Y+r.Height),color);
        void Diamond(Vector2 p,float r,Vector3 color)=>Quad(p+new Vector2(0,-r),p+new Vector2(r,0),p+new Vector2(0,r),p+new Vector2(-r,0),color);
        void Circle(Vector2 p,float radius,Vector3 color,Vector3 center,bool outlineOnly=false)
        {
            for(int i=0;i<20;i++)
            {
                float a=MathF.Tau*i/20,b=MathF.Tau*(i+1)/20;
                var u=new Vector2(MathF.Cos(a),MathF.Sin(a));var v=new Vector2(MathF.Cos(b),MathF.Sin(b));
                Quad(p+u*(radius-1.5f),p+u*radius,p+v*radius,p+v*(radius-1.5f),color);
                if(!outlineOnly)Triangle(p,p+u*(radius-1.5f),p+v*(radius-1.5f),center);
            }
        }
        void Line(Vector2 a,Vector2 b,Vector3 color,float thickness)
        {
            var d=b-a;
            if(d.LengthSquared()<1e-8f)return;
            var n=Vector2.Normalize(new(-d.Y,d.X))*thickness;
            Quad(a+n,b+n,b-n,a-n,color);
        }
        void Triangle(Vector2 a,Vector2 b,Vector2 c,Vector3 color)=>mesh.AddRange([V(a,color),V(b,color),V(c,color)]);
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Vector3 color)=>Geometry.AddQuad(mesh,V(a,color),V(b,color),V(c,color),V(d,color));
        static Vertex V(Vector2 p,Vector3 color)=>new(new(p,0),Vector3.Zero,color);
    }
}
