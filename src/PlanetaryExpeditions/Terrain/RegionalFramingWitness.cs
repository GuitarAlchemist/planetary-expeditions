using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>CPU geometry witnesses only, not a claim about atmospheric colour or rendered pixels.
/// Same perspective and native/visual mesh triangles as the regional display.</summary>
internal static class RegionalFramingWitness
{
    private const int Width=1280,Height=720,Columns=30;
    private sealed class Projection(ExploreView view,float fov)
    {
        private readonly Vector3 forward=Vector3.Normalize(view.Target-view.Eye);
        private Vector3 Right=>Vector3.Normalize(Vector3.Cross(forward,Vector3.UnitY));
        private Vector3 Up=>Vector3.Cross(Right,forward);
        public float Vertical=>MathF.Tan(fov/2);
        public float Horizontal=>Vertical*Width/Height;
        public Vector3 Camera(Vector3 p){var q=p-view.Eye;return new(Vector3.Dot(q,Right),Vector3.Dot(q,Up),Vector3.Dot(q,forward));}
        public Vector2 Pixel(Vector3 c)=>new(Width*(.5f+c.X/(2*c.Z*Horizontal)),Height*(.5f-c.Y/(2*c.Z*Vertical)));
    }
    public static void Validate(RegionalExpeditionStage route,RegionalScoutCamera camera,Vertex[][] parts,Vertex[]? backdrop)
    {
        var native=route.Stage.BuildMesh(new LandingMarker(0,0)).Vertices;
        foreach(var (fraction,mode) in new[]{(.15,"Exterior chase"),(.5,"Wide reveal")})
        {
            var d=route.Distance*fraction;var s=camera.At(d);
            if(s.Mode!=mode||s.Scout is not {} scout)throw new InvalidDataException("Missing planned framing milestone.");
            var p=new Projection(s.View,route.Stage.FieldOfView);
            var min=new Vector2(float.PositiveInfinity);var max=new Vector2(float.NegativeInfinity);
            for(int i=0;i<parts.Length;i++)
            {
                var pose=scout.Part(i);var yaw=Matrix4x4.CreateRotationY(pose.W);
                foreach(var v in parts[i])
                {
                    var c=p.Camera(scout.Position+Vector3.TransformNormal(v.Position,yaw));
                    if(c.Z<=.1f)throw new InvalidDataException("Scout mesh clipped behind eye.");
                    var xy=p.Pixel(c);min=Vector2.Min(min,xy);max=Vector2.Max(max,xy);
                }
            }
            var size=max-min;
            if(min.X<0||max.X>Width||min.Y<0||max.Y>Height||size.X<150||size.Y<40)
                throw new InvalidDataException(FormattableString.Invariant($"Scout framing {mode}: clipped or too small ({size.X:F1} x {size.Y:F1}px)."));
            int skylineColumns=0;float meanSky=0;
            if(backdrop is not null)
            {
                var near=native.Select(v=>p.Camera(v.Position)).ToArray();
                var far=backdrop.Select(v=>p.Camera(v.Position)).ToArray();
                // For each column the vertical screen-plane intersects triangle edges.
                // The highest valid intersection bounds the terrain skyline exactly
                // at this sampled column (both near and far display passes).
                for(int i=0;i<Columns;i++)
                {
                    float x=.06f+.68f*(i+.5f)/Columns;
                    float m=(2*x-1)*p.Horizontal;
                    float top=1;
                    Scan(near,route.Stage.ViewDistance);Scan(far,25000);
                    meanSky+=Math.Clamp(top,0,1);
                    if(top is >=.26f and <=.82f)skylineColumns++;
                    void Scan(Vector3[] mesh,float farClip)
                    {
                        for(int j=0;j<mesh.Length;j+=3)
                        {
                            var a=mesh[j];var b=mesh[j+1];var c=mesh[j+2];
                            float da=a.X-m*a.Z,db=b.X-m*b.Z,dc=c.X-m*c.Z;
                            if((da>0&&db>0&&dc>0)||(da<0&&db<0&&dc<0))continue;
                            Edge(a,b,da,db);Edge(b,c,db,dc);Edge(c,a,dc,da);
                        }
                        void Edge(Vector3 a,Vector3 b,float da,float db)
                        {
                            if(da==0)Point(a);if(db==0)Point(b);
                            if((da<0)==(db<0)||da==db)return;
                            Point(Vector3.Lerp(a,b,da/(da-db)));
                        }
                        void Point(Vector3 v)
                        {
                            if(v.Z>=.1f&&v.Z<=farClip)top=Math.Min(top,.5f-v.Y/(2*v.Z*p.Vertical));
                        }
                    }
                }
                meanSky/=Columns;
                if(skylineColumns<18||meanSky<.10f)throw new InvalidDataException(FormattableString.Invariant($"Scout horizon geometry {mode}: {skylineColumns}/{Columns} columns, {meanSky:P1} sky."));
            }
            Console.WriteLine(FormattableString.Invariant($"REGIONAL FRAMING CPU {mode}: scout {size.X:F1}x{size.Y:F1}px, centre {(min.X+max.X)/2:F1},{(min.Y+max.Y)/2:F1}; projected horizon {skylineColumns}/{Columns}, geometric sky {meanSky:P1} (not rendered photometry)."));
        }
    }
}
