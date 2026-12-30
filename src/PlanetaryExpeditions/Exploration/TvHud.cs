using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

internal enum TvHudMode { Walk, Rover, Flight, Telescope, Cinema }
internal enum TvHudWorld { Jezero, Phobos, Deimos, Unregistered }

/// <summary>Read-only simulated camera telemetry, rounded so a steady view reuses its mesh.</summary>
internal readonly record struct TvHudSample(int Width,int Height,TvHudWorld World,TvHudMode Mode,int? Heading,int? Elevation,int? Agl,int? RoverDistance,bool Arrival=false,TvNavSample? Navigation=null,TvCompassSample? FlightCompass=null,string? Stop=null)
{
    public static TvHudSample Create(int width,int height,TvHudWorld world,TvHudMode mode,Vector3 eye,Vector3 direction,float? ground,Vector3? rover)
    {
        var horizontal=Math.Sqrt((double)direction.X*direction.X+(double)direction.Z*direction.Z);
        var total=Math.Sqrt(horizontal*horizontal+(double)direction.Y*direction.Y);
        var bearing=total>0&&double.IsFinite(total)&&horizontal/total>.001?MarsLocation.Heading(direction):(int?)null;
        var elevation=total>0&&double.IsFinite(total)?(int?)Math.Round(Math.Atan2(direction.Y,horizontal)*180/Math.PI):null;
        return new(width,height,world,mode,bearing,elevation,Metres(ground is {} land?eye.Y-land:null),
            Metres(rover is {} p?Vector2.Distance(new(eye.X,eye.Z),new(p.X,p.Z)):null));
    }
    private static int? Metres(float? value)=>value is >=0 and <=999999f?(int)MathF.Round(value.Value):null;
}

/// <summary>The title is shown for a bounded window after entering a distinct moon scene.
/// Repeat observations do not extend it; menus may obscure it but never reset its timer.</summary>
internal sealed class TvHudArrival
{
    public const double Seconds=5;
    private TvHudWorld? previous;
    private double until;
    public bool Observe(TvHudWorld world,double now)
    {
        if(previous!=world)
        {
            previous=world;
            until=now+Seconds;
        }
        return world is TvHudWorld.Phobos or TvHudWorld.Deimos&&now<until;
    }
}

// World-anchored augmented-reality annotation, projected with the exact rendered Vulkan camera.
// It is deliberately a HUD, not a claim about the visibility or physical existence of a sign.
internal readonly record struct TvNavSample(Vector2? Marker,Vector2? Base,int Metres,Vector2? Step1,Vector2? Step2,Vector2? Step3)
{
    internal static Vector2? Project(Vector3 point,Matrix4x4 vp)
    {
        var clip=Vector4.Transform(new Vector4(point,1),vp);
        if (!float.IsFinite(clip.W)||clip.W<=0.01f) return null;
        var p=new Vector2(clip.X/clip.W,clip.Y/clip.W);
        if (!float.IsFinite(p.X)||!float.IsFinite(p.Y)||MathF.Abs(p.X)>.94f||MathF.Abs(p.Y)>.88f) return null;
        return (p+Vector2.One)/2;
    }
    internal static TvNavSample? Create(Vector3 eye,MarsLocation anchor,Func<float,float,float?> ground,Matrix4x4 vp)
    {
        var offset=anchor.LocalOffsetTo(MarsLocation.JezeroSol91);
        if (ground(offset.X,offset.Y) is not {} height||!float.IsFinite(height))return null;
        var goal=Geometry.World(offset.X,offset.Y,height);
        var delta=goal-eye;delta.Y=0;
        var distance=delta.Length();
        if(!float.IsFinite(distance))return null;
        Vector2? Step(float metres)
        {
            if(distance<=metres+1)return null;
            var point=eye+delta/distance*metres;
            if(ground(point.X,-point.Z) is not {} h||!float.IsFinite(h))return null;
            return Project(point with {Y=h+.04f},vp);
        }
        return new(Project(goal+Vector3.UnitY*2.5f,vp),Project(goal,vp),(int)MathF.Round(distance),Step(8),Step(16),Step(24));
    }
}
// The four world cardinals are projected from the virtual airspace, not camera-relative labels.
// Airframe heading and measured simulated horizontal speed are separate from the orbiting camera.
internal readonly record struct TvCompassSample(int Heading,int SpeedTenths,Vector2? North,Vector2? East,Vector2? South,Vector2? West)
{
    internal static TvCompassSample? Create(Vector3 eye,Matrix4x4 vp,float yaw,float speed)
    {
        if(!float.IsFinite(yaw)||!float.IsFinite(speed)||speed<0)return null;
        int heading=((int)MathF.Round(float.RadiansToDegrees(yaw))%360+360)%360;
        Vector2? Project(float east,float north)=>TvNavSample.Project(eye+Geometry.World(east*100,north*100,2),vp);
        return new(heading,(int)MathF.Round(speed*10),Project(0,1),Project(1,0),Project(0,-1),Project(-1,0));
    }
}
internal static class TvHud
{
    public const string Variable="PLANETARY_TV_HUD";
    public static bool Enabled(string? value)=>value=="1";
    // Geometry is authored in 720p virtual pixels then scaled uniformly to the framebuffer.
    // This retains genuine FreeType glyph coverage while bounding CPU vertex cost on 4K.
    public const int FontSize=24,SafeInset=44,PanelHeight=96,Gap=20;
    public static readonly Vector3 Ink=new(.95f,.95f,.93f), Panel=new(.015f,.018f,.021f), Accent=new(.95f,.74f,.37f);
    public readonly record struct Box(float X,float Y,float Width,float Height);
    public sealed record Layout(float Scale,Box Left,Box Right,string[] LeftRows,string[] RightRows,Box? Arrival,string[] ArrivalRows);

    public static Layout? Plan(TvHudSample s,bool french,string? scopeRange=null)
    {
        if(s.Width<800||s.Height<450)return null;
        float scale=MathF.Max(s.Height/720f,s.Width/1280f);
        float w=s.Width/scale,h=s.Height/scale;
        if(w<1050||h<580)return null; // no tiny unreadable pop-up; keep default layout
        float panelWidth=(w-2*SafeInset-Gap)*.375f, y=h-SafeInset-PanelHeight;
        string world=s.World switch {TvHudWorld.Jezero=>"Jezero",TvHudWorld.Phobos=>"PHOBOS",TvHudWorld.Deimos=>french?"DÉIMOS":"DEIMOS",_=>french?"Scène locale":"Local scene"};
        string mode=s.Mode switch {TvHudMode.Walk=>french?"Marche":"Walk",TvHudMode.Rover=>"Perseverance",TvHudMode.Flight=>"Ingenuity",TvHudMode.Telescope=>french?"Télescope":"Telescope",_=>french?"Cinéma":"Cinema"};
        string n(int? x)=>x is {} value?value.ToString(CultureInfo.InvariantCulture):"--";
        string heading=s.Heading is {} az?((french?new[]{"N","NE","E","SE","S","SO","O","NO"}:new[]{"N","NE","E","SE","S","SW","W","NW"})[((az+22)/45)%8]+" "+az.ToString("000",CultureInfo.InvariantCulture)+"°"):"--";
        string metrics=s.Mode==TvHudMode.Telescope?$"{(french?"Cap":"Head")} {heading}  {(french?"Él":"El")} {n(s.Elevation)}°":$"{(french?"Cap":"Head")} {heading}  {(french?"Ht cam":"Cam ht")} {n(s.Agl)} m";
        string detail=s.Mode==TvHudMode.Telescope?$"{(french?"Portée virtuelle":"Virtual range")} : {scopeRange??"--"}":s.World==TvHudWorld.Jezero?$"Perseverance : {n(s.RoverDistance)} m {(french?"au sol":"ground")}":(french?"Repère local simulé":"Simulated local frame");
        if(s.Mode==TvHudMode.Rover)detail=french?"Caméra de conduite":"Driving camera";
        if(s.Stop is {Length:>0} stop)detail=(french?"Arrêt : ":"Stopped: ")+stop;
        string controls=s.Mode switch {
            TvHudMode.Telescope=>french?"Molette : zoom / sortie":"Wheel: zoom / exit",
            TvHudMode.Rover=>french?"ZQSD / WASD · Esc : sortir":"WASD / arrows · Esc: exit",
            TvHudMode.Flight=>french?"ZQSD · V : vue · Esc : poser":"WASD · V: view · Esc: land",
            TvHudMode.Cinema=>french?"Esc : retour":"Esc: return",
            _=>french?"ZQSD / WASD · Tab : choix":"WASD / arrows · Tab: select"};
        // The present scene's sun is a user-controlled illustrative light, not an astronomical clock.
        string light=french?"Éclairage illustratif":"Illustrative lighting";
        bool arrival=s.Arrival&&s.World is TvHudWorld.Phobos or TvHudWorld.Deimos;
        const float titleWidth=460,titleHeight=112;
        // The arrival stage resets to the illustrative Mars-facing camera; this wording
        // describes that arrival viewpoint, not a measured orbital fix or a live visibility claim.
        string[] leftRows=[world+" / "+mode,metrics,light],rightRows=[detail,controls];
        if(s.Mode==TvHudMode.Flight&&s.FlightCompass is {} compass)
        {
            var speed=(compass.SpeedTenths/10f).ToString("F1",CultureInfo.InvariantCulture);
            leftRows=[world+" / "+mode,metrics,$"{(french?"Vitesse":"Speed")} {speed} m/s  {(french?"Cap":"Hdg")} {compass.Heading:000}°"];
            rightRows=[detail,controls,light];
        }
        return new(scale,new(SafeInset,y,panelWidth,PanelHeight),new(w-SafeInset-panelWidth,y,panelWidth,PanelHeight),leftRows,rightRows,
            arrival?new Box((w-titleWidth)/2,SafeInset,titleWidth,titleHeight):null,
            arrival?[world,french?"Vue sur Mars (illustrative)":"Mars view (illustrative)"]:[]);
    }

    public static Vertex[] BottomBackplates(TvHudSample sample,string? scopeRange=null)
    {
        if(RealText.Active is not {} font||Plan(sample,font.IsFrench,scopeRange) is not {} layout)return [];
        var mesh=new List<Vertex>(12);
        foreach(var box in new[]{layout.Left,layout.Right})
        {
            Vertex V(float x,float y)=>new(new Vector3(x*layout.Scale,y*layout.Scale,.52f),Vector3.Zero,Panel);
            Geometry.AddQuad(mesh,V(box.X,box.Y),V(box.X+box.Width,box.Y),V(box.X+box.Width,box.Y+box.Height),V(box.X,box.Y+box.Height));
        }
        return [..mesh];
    }
    public static Vertex[] NativeGlyphs(TvHudSample sample,string? scopeRange=null)
    {
        if(RealText.Active is not {} font||Plan(sample,font.IsFrench,scopeRange) is not {} layout)return [];
        var mesh=new List<Vertex>();
        void Word(string text,Vector2 centre,Vector3 ink,int size,float maxWidth)
        {
            int px=Math.Clamp((int)MathF.Round(size*layout.Scale),1,128);
            int low=Math.Clamp((int)MathF.Ceiling(20*layout.Scale),1,px);
            while(px>=low&&font.Layout(text,px).Width>maxWidth*layout.Scale)px--;
            if(px>=low&&font.Layout(text,px).Missing==0)font.AddHudWord(mesh,text,centre*layout.Scale,ink,px);
        }
        if(layout.Arrival is {} banner)
        {
            // Draw backplate in this blended pass first, then the native text.
            Vertex V(float x,float y)=>new(new(x*layout.Scale,y*layout.Scale,.85f),Vector3.Zero,Panel);
            Geometry.AddQuad(mesh,V(banner.X,banner.Y),V(banner.X+banner.Width,banner.Y),V(banner.X+banner.Width,banner.Y+banner.Height),V(banner.X,banner.Y+banner.Height));
            Word(layout.ArrivalRows[0],new(banner.X+banner.Width/2,banner.Y+36),Accent,50,banner.Width-24);
            Word(layout.ArrivalRows[1],new(banner.X+banner.Width/2,banner.Y+83),Ink,30,banner.Width-24);
        }
        Draw(layout.Left,layout.LeftRows);Draw(layout.Right,layout.RightRows);
        if(sample.Navigation is {Marker: {} marker} nav)
        {
            float width=sample.Width/layout.Scale,height=sample.Height/layout.Scale;var at=marker*new Vector2(width,height);
            if(at.Y<=layout.Left.Y-35)
            {
                var text=nav.Metres<=1?(font.IsFrench?"SOL 91  ARRIVÉE":"SOL 91  ARRIVED"):$"SOL 91  {nav.Metres} m";
                Word(text,new(Math.Clamp(at.X,130,width-130),Math.Max(24,at.Y-26)),new(.70f,1f,1f),24,250);
            }
        }
        if(sample.FlightCompass is {} compass)
        {
            var width=sample.Width/layout.Scale;var height=sample.Height/layout.Scale;
            var cyan=new Vector3(.70f,1,1);
            Word($"{(font.IsFrench?"CAP":"HDG")} {compass.Heading:000}°",new(width/2,32),cyan,26,220);
            foreach(var (name,point) in new[]{("N",compass.North),("E",compass.East),("S",compass.South),(font.IsFrench?"O":"W",compass.West)})
                if(point is {} p&&p.Y*height<layout.Left.Y-30)Word(name,p*new Vector2(width,height)-new Vector2(0,24),cyan,23,60);
        }
        return [..mesh];
        void Draw(Box box,string[] rows)
        {
            for(int i=0;i<rows.Length;i++)Word(rows[i],new(box.X+box.Width/2,box.Y+20+i*28),i==0?Accent:Ink,FontSize,box.Width-24);
        }
    }
    public static Vertex[] Build(TvHudSample sample,string? scopeRange=null,bool nativeGlyphs=false)
    {
        if(RealText.Active is not {} font||Plan(sample,font.IsFrench,scopeRange) is not {} layout)return [];
        var mesh=new List<Vertex>();
        if(layout.Arrival is {} banner)
        {
            var title=layout.ArrivalRows[0];var subtitle=layout.ArrivalRows[1];
            if(font.Layout(title,50) is {Missing:0} titleText&&titleText.Width<=banner.Width-24&&font.Layout(subtitle,30) is {Missing:0} subtitleText&&subtitleText.Width<=banner.Width-24)
            {
                if(!nativeGlyphs)font.AddWheelWord(mesh,title,new(banner.X+banner.Width/2,banner.Y+36),Accent,Panel,50);
                if(!nativeGlyphs)font.AddWheelWord(mesh,subtitle,new(banner.X+banner.Width/2,banner.Y+83),Ink,Panel,30);
                Quad(banner.X,banner.Y,banner.Width,3,Accent);
                if(!nativeGlyphs)Quad(banner.X,banner.Y,banner.Width,banner.Height,Panel);
            }
        }
        Draw(layout.Left,layout.LeftRows); Draw(layout.Right,layout.RightRows);
        if(sample.Navigation is {} nav) DrawNavigation(nav);
        return [..mesh.Select(v=>v with { Position=v.Position*layout.Scale })];
        void DrawNavigation(TvNavSample nav)
        {
            var cyan=new Vector3(.30f,.91f,.94f);
            var width=sample.Width/layout.Scale; var height=sample.Height/layout.Scale;
            Vector2 Screen(Vector2 p)=>p*new Vector2(width,height);
            void Line(Vector2 a,Vector2 b,float widthPx)
            {
                var d=b-a;if(d.LengthSquared()<.001f)return;
                var n=Vector2.Normalize(new(-d.Y,d.X))*widthPx*.5f;
                Vertex V(Vector2 q)=>new(new(q.X,q.Y,0),Vector3.Zero,cyan);
                Geometry.AddQuad(mesh,V(a+n),V(a-n),V(b-n),V(b+n));
            }
            void Diamond(Vector2 centre,float r)
            {
                var top=centre-new Vector2(0,r);var right=centre+new Vector2(r,0);var bottom=centre+new Vector2(0,r);var left=centre-new Vector2(r,0);
                Line(top,right,2);Line(right,bottom,2);Line(bottom,left,2);Line(left,top,2);
            }
            foreach(var step in new[]{nav.Step1,nav.Step2,nav.Step3})if(step is {} p)
            {
                var centre=Screen(p);if(centre.Y<layout.Left.Y-12)Diamond(centre,5);
            }
            if(nav.Marker is not {} marker)return;
            var at=Screen(marker);if(at.Y>layout.Left.Y-35)return;
            if(nav.Base is {} groundPoint)Line(at,Screen(groundPoint),1.5f);
            Diamond(at,10);
            var text=nav.Metres<=1?(font.IsFrench?"SOL 91  ARRIVÉE":"SOL 91  ARRIVED"):$"SOL 91  {nav.Metres} m";
            var x=Math.Clamp(at.X,130,width-130);var y=Math.Max(24,at.Y-26);
            if(font.Layout(text,22) is {Missing:0} measured&&measured.Width<250)
                if(!nativeGlyphs)font.AddWheelWord(mesh,text,new(x,y),cyan,Panel,22);
        }
        void Draw(Box box,string[] rows)
        {
            for(int i=0;i<rows.Length;i++)
            {
                var size=FontSize;
                // Refuse overflow rather than clipping words. Standard 16:9 labels must fit >= 20px.
                while(size>=20 && font.Layout(rows[i],size).Width>box.Width-24)size--;
                if(size<20||font.Layout(rows[i],size).Missing!=0)continue;
                if(!nativeGlyphs)font.AddWheelWord(mesh,rows[i],new(box.X+box.Width/2,box.Y+20+i*28),i==0?Accent:Ink,Panel,size);
            }
            Quad(box.X,box.Y,box.Width,3,Accent);
            // The two bottom backplates are rendered in a separate alpha-blended pass.
        }
        void Quad(float x,float y,float w,float h,Vector3 color)=>Geometry.AddQuad(mesh,new(new(x,y,0),Vector3.Zero,color),new(new(x+w,y,0),Vector3.Zero,color),new(new(x+w,y+h,0),Vector3.Zero,color),new(new(x,y+h,0),Vector3.Zero,color));
    }
}
