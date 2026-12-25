using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Projected transparent forward-sensor HUD. Position.Z carries alpha
/// only in the dedicated veil fragment; normals remain zero for the screen ABI.</summary>
internal static class MonocycleForwardHud
{
    public const string Variable="PLANETARY_MONOCYCLE_FORWARD_HUD";
    public const float MaxAlpha=.88f;
    internal static float? GradePercent(MonocycleTerrainPanel? data,int heading)
    {
        if(data is null||data.Heights.Length!=MonocycleTerrainPanel.Columns*MonocycleTerrainPanel.Rows)return null;
        const int cols=MonocycleTerrainPanel.Columns;
        int c=MonocycleTerrainPanel.Rows/2*cols+cols/2;
        var west=data.Heights[c-1];var east=data.Heights[c+1];var north=data.Heights[c-cols];var south=data.Heights[c+cols];
        if(!float.IsFinite(west)||!float.IsFinite(east)||!float.IsFinite(north)||!float.IsFinite(south))return null;
        float yaw=float.DegreesToRadians(heading);
        return 100*((east-west)/4*MathF.Sin(yaw)+(north-south)/4*MathF.Cos(yaw));
    }
    internal static float HorizonY(float pitchDegrees,float verticalFovDegrees=MonocycleInterior.VerticalFovDegrees)=>
        .5f+MathF.Tan(float.DegreesToRadians(pitchDegrees))/(2*MathF.Tan(float.DegreesToRadians(verticalFovDegrees)/2));
    internal static float HeadingX(int course,int mark,float aspect)
    {
        var delta=MonocycleInstruments.HeadingDelta(course,mark);
        return .5f+MathF.Tan(float.DegreesToRadians(delta))/(2*aspect*MathF.Tan(float.DegreesToRadians(MonocycleInterior.VerticalFovDegrees)/2));
    }
    internal static string FlightState(MonocycleHudSample s,bool fr)
    {
        if(!s.Offroad)return "";
        if(s.JumpRefused)return fr?"SAUT REFUSÉ":"JUMP REFUSED";
        if(!s.Airborne)return fr?"AU SOL":"GROUND";
        return s.Vertical10>0?fr?"MONTÉE":"ASCENT":s.Vertical10<0?fr?"DESCENTE":"DESCENT":fr?"APOGÉE":"APEX";
    }
    internal static Vertex[] Build(MonocycleHudSample s,int budget=int.MaxValue)
    {
        if(!s.ForwardHud||!s.Cockpit||!s.Active||RealText.Active is not {} font||s.W<640||s.H<360)return [];
        var mesh=new List<Vertex>();
        float scale=MonocycleHud.Scale(s.W,s.H),w=s.W/scale,h=s.H/scale;
        var cyan=new Vector3(.42f,.97f,.99f);var white=new Vector3(.79f,.99f,1f);var amber=new Vector3(1f,.61f,.22f);
        bool fr=font.IsFrench;
        string T(string english,string french)=>fr?french:english;
        Vector2 P(float x,float y)=>new(x*w,y*h);
        Vertex V(Vector2 p,Vector3 color,float opacity)=>new(new(p*scale,Math.Clamp(opacity,0,MaxAlpha)),Vector3.Zero,color);
        void Line(Vector2 a,Vector2 b,float thickness,Vector3 c,float alpha=.65f)
        {
            if(Vector2.DistanceSquared(a,b)<1e-5f||mesh.Count>budget-6)return;
            var d=b-a;var n=Vector2.Normalize(new(-d.Y,d.X))*thickness*.5f;
            Geometry.AddQuad(mesh,V(a+n,c,alpha),V(a-n,c,alpha),V(b-n,c,alpha),V(b+n,c,alpha));
        }
        void Stroke(Vector3 c,float alpha,params Vector2[] p){for(int i=1;i<p.Length;i++)Line(p[i-1],p[i],1.2f,c,alpha);}
        void Word(string value,float x,float y,int px,Vector3 color,float alpha=.88f)
        {
            // FreeType supplies glyph coverage in the intermediate RGB over black.
            // Convert it to per-vertex alpha; no opaque glyph rectangles.
            var glyphs=new List<Vertex>();
            font.AddWheelWord(glyphs,value,P(x,y),Vector3.One,Vector3.Zero,px);
            if(glyphs.Count>budget-mesh.Count)return; // omit whole caption, never half a glyph triangle
            foreach(var g in glyphs)
                mesh.Add(V(new(g.Position.X,g.Position.Y),color,g.Color.X*alpha));
        }

        float pitch=s.Pitch10/10f;
        if(s.Offroad)
        {
            var status=FlightState(s,fr);var ink=s.Airborne||s.JumpRefused?amber:cyan;
            Word(status,.793f,.411f,11,ink);
            if(s.Airborne)
            {
                Word(FormattableString.Invariant($"V/S {s.Vertical10/10f:+0.0;-0.0;0.0} m/s"),.793f,.443f,11,ink);
                // Indicator moves with actual vertical velocity, not invented altitude/acceleration.
                float y=.478f-Math.Clamp(s.Vertical10/32f,-1,1)*.026f;
                Line(P(.85f,.452f),P(.85f,.504f),.9f,cyan,.52f);
                Stroke(ink,.85f,P(.842f,y-.006f),P(.85f,y),P(.842f,y+.006f));
            }
            else if(!s.JumpRefused)Word(T("SPACE / HOP","ESPACE / SAUT"),.793f,.443f,9,cyan,.65f);
        }
        else Word(FormattableString.Invariant($"{T("CAM","CAM")} {pitch:+0.0;-0.0;0.0}°"),.793f,.411f,12,white,.73f);
        if(s.Blocked)Word(T("TERRAIN LIMIT","LIMITE TERRAIN"),.5f,.594f,13,amber);

        // True angular heading tape projected onto the actual camera intrinsics.
        Word(FormattableString.Invariant($"{T("HDG","CAP")} {s.Heading:000}°"),.5f,.166f,13,white);
        Line(P(.32f,.212f),P(.68f,.212f),.9f,cyan,.48f);
        for(int mark=0;mark<360;mark+=5)
        {
            int delta=MonocycleInstruments.HeadingDelta(s.Heading,mark);
            if(Math.Abs(delta)>45)continue;
            float x=HeadingX(s.Heading,mark,w/h);
            if(x<.32f||x>.68f)continue;
            float y=mark%10==0?.229f:.221f;
            Line(P(x,.212f),P(x,y),1f,cyan,mark%10==0?.70f:.46f);
            if(mark%15==0)Word(mark%90==0?new[]{"N","E","S",fr?"O":"W"}[mark/90]:mark.ToString("000"),x,.242f,9,white,.8f);
        }
        Stroke(amber,.85f,P(.491f,.199f),P(.5f,.210f),P(.509f,.199f));
        Stroke(cyan,.54f,P(.294f,.202f),P(.307f,.212f),P(.32f,.212f));
        Stroke(cyan,.54f,P(.68f,.212f),P(.693f,.212f),P(.706f,.202f));

        // Narrow peripheral speed scale, using actual controller speed and limit.
        Word(T("VEL","VIT"),.208f,.294f,10,cyan,.75f);
        Word(FormattableString.Invariant($"{s.Speed10/10f:0.0}"),.208f,.324f,18,white);
        Word("m/s",.208f,.350f,10,white,.75f);
        Stroke(cyan,.55f,P(.166f,.280f),P(.145f,.30f),P(.145f,.365f),P(.166f,.388f));
        Stroke(cyan,.55f,P(.25f,.280f),P(.273f,.30f),P(.273f,.365f),P(.25f,.388f));
        float needle=.483f-.086f*MonocycleInstruments.SpeedFraction(s.Speed10,s.SpeedLimit10);
        for(int i=0;i<=4;i++)
        {
            float y=.483f-i*.086f/4;
            Line(P(.173f,y),P(i%2==0?.189f:.182f,y),.9f,cyan,.52f);
        }
        Line(P(.168f,.397f),P(.168f,.483f),.8f,cyan,.47f);
        Stroke(amber,.86f,P(.161f,needle-.006f),P(.17f,needle),P(.161f,needle+.006f));
        Word("0",.204f,.483f,9,cyan,.62f);
        Word(FormattableString.Invariant($"{s.SpeedLimit10/10f:0.#}"),.204f,.397f,9,cyan,.62f);

        // Screen-space reference horizon from actual camera pitch (world-up,
        // no fictitious IMU roll). Split the pitch ladder well away from centre.

        float Horizon(float mark)=>HorizonY(pitch-mark);
        for(int deg=-10;deg<=10;deg+=5)
        {
            float y=Horizon(deg);if(y<.30f||y>.565f)continue;
            if(deg==0)
            {
                Stroke(cyan,.72f,P(.35f,y),P(.40f,y),P(.418f,y-.006f),P(.452f,y-.006f));
                Stroke(cyan,.72f,P(.548f,y-.006f),P(.582f,y-.006f),P(.60f,y),P(.65f,y));
            }
            else
            {
                Line(P(.385f,y),P(.425f,y),.85f,cyan,.42f);
                Line(P(.575f,y),P(.615f,y),.85f,cyan,.42f);
                if(Math.Abs(deg)==10)Word(FormattableString.Invariant($"{deg:+0;-0}"),.369f,y,9,cyan,.58f);
                if(Math.Abs(deg)==10)Word(FormattableString.Invariant($"{deg:+0;-0}"),.631f,y,9,cyan,.58f);
            }
        }
        // Minimal collimation reticle, central 9% of width remains completely clear.
        Stroke(cyan,.62f,P(.455f,.48f),P(.445f,.48f),P(.445f,.465f));
        Stroke(cyan,.62f,P(.545f,.48f),P(.555f,.48f),P(.555f,.465f));
        Stroke(cyan,.62f,P(.455f,.52f),P(.445f,.52f),P(.445f,.535f));
        Stroke(cyan,.62f,P(.545f,.52f),P(.555f,.52f),P(.555f,.535f));

        // Local terrain derivative, only if all four neighbouring native samples exist.
        Word("DTM",.793f,.300f,10,cyan,.73f);
        if(GradePercent(s.Terrain,s.Heading) is {} grade)
            Word(FormattableString.Invariant($"{grade:+0.0;-0.0;0.0}%"),.793f,.329f,16,white);
        else Word(T("UNKNOWN","INCONNU"),.793f,.329f,12,white,.75f);
        Word(T("LOCAL GRADE","PENTE LOCALE"),.793f,.355f,9,cyan,.64f);
        Stroke(cyan,.55f,P(.75f,.28f),P(.727f,.30f),P(.727f,.365f),P(.75f,.388f));
        Stroke(cyan,.55f,P(.835f,.28f),P(.857f,.30f),P(.857f,.365f),P(.835f,.388f));
        return [..mesh];
    }
}
