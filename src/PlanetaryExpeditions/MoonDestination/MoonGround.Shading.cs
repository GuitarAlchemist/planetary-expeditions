using System.Numerics;

namespace PlanetaryExpeditions;

internal enum MoonSurveyShading { None, Phobos, Deimos }

/// <summary>Optional lighting-only reconstruction of the coarse survey's normal field. Heights and collision never read it.</summary>
internal sealed partial class MoonGround
{
    public const string SmoothNormalsVariable = "PLANETARY_DEIMOS_SMOOTH_NORMALS";
    internal static bool SelectSmoothNormals(bool isDeimos, string? setting) => isDeimos && setting == "1";
    public const string SurveyShadingVariable="PLANETARY_MOON_SURVEY_SHADING";
    internal static MoonSurveyShading SelectSurveyShading(bool isDeimos,string? setting)=>setting=="1"
        ?(isDeimos?MoonSurveyShading.Deimos:MoonSurveyShading.Phobos):MoonSurveyShading.None;
    private readonly MoonSurveyShading _surveyShading;

    private readonly Vector3[]? _vertexNormals;
    private readonly Vector2[]? _coarseCorrection, _fineCorrection;

    // Area weighting avoids treating many small triangles as evidence of a steeper slope.
    private Vector3[] BuildVertexNormals()
    {
        var sums = new Vector3[_corners.Length];
        for (var t = 0; t < _triangles.Length; t += 3)
        {
            var (a,b,c) = Facet(t);
            Vector3 Offset((double E,double N,double U) p) => Geometry.World((float)(p.E-a.E), (float)(p.N-a.N), (float)(p.U-a.U));
            var area = Vector3.Cross(Offset(b), Offset(c));
            for (var k = 0; k < 3; k++) sums[_triangles[t+k]] += area;
        }
        for (var i = 0; i < sums.Length; i++)
            if (sums[i].LengthSquared() > 0) sums[i] = Vector3.Normalize(sums[i]);
        return sums;
    }

    // Interpolate the same field at a native triangle's clipped corners and at fine or coarse grid nodes.
    // Only light the neighbourhood of the landing patch this way: elsewhere the body keeps its native facets.
    private Vector3 SurfaceNormal(int t, double e, double n, double u, Vector3 fallback)
    {
        if (_vertexNormals is not { } normals) return fallback;
        if(_surveyShading!=MoonSurveyShading.None)return FullSurveyNormal(t,e,n,u,fallback,normals);
        const double inner = 400, outer = 1200; // metres in the local frame
        var distance = Math.Sqrt(e*e+n*n+u*u);
        if (distance >= outer) return fallback;
        var (a,b,c) = Facet(t);
        var det = (b.N-c.N)*(a.E-c.E)+(c.E-b.E)*(a.N-c.N);
        if (det <= 1e-9) return fallback; // no top-facing height field here
        var wa = (float)(((b.N-c.N)*(e-c.E)+(c.E-b.E)*(n-c.N))/det);
        var wb = (float)(((c.N-a.N)*(e-c.E)+(a.E-c.E)*(n-c.N))/det);
        var normal = normals[_triangles[t]]*wa + normals[_triangles[t+1]]*wb + normals[_triangles[t+2]]*(1-wa-wb);
        if (!(normal.Y > .1f)) return fallback; // leave overhangs/vertical walls alone
        var weight = MoonRegolith.Ease((float)((outer-distance)/(outer-inner)));
        return Vector3.Normalize(Vector3.Lerp(fallback, Vector3.Normalize(normal), weight));
    }

    // The measured native faces remain exactly the same. Interpolate their area-weighted indexed
    // normals in 3D, including near-vertical facets and clipped corners, without a new silhouette.
    // Smoother shading is a visual reconstruction, not an additional topographic observation.
    private Vector3 FullSurveyNormal(int t,double e,double n,double u,Vector3 fallback,Vector3[] normals)
    {
        var (a,b,c)=Facet(t);
        var (be,bn,bu)=(b.E-a.E,b.N-a.N,b.U-a.U);
        var (ce,cn,cu)=(c.E-a.E,c.N-a.N,c.U-a.U);
        var (pe,pn,pu)=(e-a.E,n-a.N,u-a.U);
        var bb=be*be+bn*bn+bu*bu;var cc=ce*ce+cn*cn+cu*cu;var bc=be*ce+bn*cn+bu*cu;
        var pb=pe*be+pn*bn+pu*bu;var pc=pe*ce+pn*cn+pu*cu;var determinant=bb*cc-bc*bc;
        var face=fallback.LengthSquared()>0?fallback:Vector3.Normalize(Vector3.Cross(
            Geometry.World((float)be,(float)bn,(float)bu),Geometry.World((float)ce,(float)cn,(float)cu)));
        if(!(determinant>1e-12*bb*cc)||!float.IsFinite(face.LengthSquared()))return fallback;
        // Also clamp the tiny skirt extrapolation to its parent facet's normal field.
        var wb=Math.Clamp((pb*cc-pc*bc)/determinant,0,1);var wc=Math.Clamp((pc*bb-pb*bc)/determinant,0,1);
        var wa=Math.Clamp(1-wb-wc,0,1);var total=wa+wb+wc;
        if(!(total>0))return face;
        var blended=normals[_triangles[t]]*(float)(wa/total)+normals[_triangles[t+1]]*(float)(wb/total)+normals[_triangles[t+2]]*(float)(wc/total);
        if(!(blended.LengthSquared()>1e-12f))return face;
        return CreaseBlend(face,Vector3.Normalize(blended),_surveyShading);
    }

    // A strict crease policy for the high-resolution, blockier Phobos model; a gentler policy for
    // the much coarser, rounded Deimos model. No shading-only alteration may reverse a face normal.
    internal static Vector3 CreaseBlend(Vector3 face,Vector3 smooth,MoonSurveyShading style)
    {
        if(style==MoonSurveyShading.None)return face;
        var dot=Math.Clamp(Vector3.Dot(face,smooth),-1f,1f);
        var (full,reject)=style==MoonSurveyShading.Phobos?(15f,45f):(35f,75f);
        var fullCos=MathF.Cos(float.DegreesToRadians(full));var rejectCos=MathF.Cos(float.DegreesToRadians(reject));
        var weight=MoonRegolith.Ease((dot-rejectCos)/(fullCos-rejectCos));
        return weight<=0?face:Vector3.Normalize(Vector3.Lerp(face,smooth,weight));
    }
    // A normal encodes two slopes. Replace only the measured slope in the existing derivative, not grain,
    // craters or bumps. Building this table once avoids facet searches per triangle or per frame.
    private Vector2[] SlopeCorrections(int side, int half, float step)
    {
        var heights = new float?[side*side];
        var slopes = new Vector2[heights.Length];
        for (var j = 0; j < side; j++)
        for (var i = 0; i < side; i++)
        {
            var (e,n) = (i*step-half, j*step-half);
            if (Top(e,n) is not { } hit) continue;
            var at = j*side+i;
            heights[at] = (float)hit.Up;
            var normal = SurfaceNormal(hit.Facet*3, e, n, hit.Up, Vector3.Zero);
            // An overhang or an unusable projected normal is not a horizontal plane: keep its original slope.
            slopes[at] = normal.Y > .1f ? new(-normal.X/normal.Y, normal.Z/normal.Y) : new(float.NaN);
        }
        for (var j = 0; j < side; j++)
        for (var i = 0; i < side; i++)
        {
            var at = j*side+i;
            if (heights[at] is not { } h) continue;
            if (!float.IsFinite(slopes[at].X)) { slopes[at] = Vector2.Zero; continue; }
            float Slope(float? a, float? b) => ((b ?? h)-(a ?? h)) / ((a is null || b is null ? 1 : 2)*step);
            var east = Slope(i>0 ? heights[at-1] : null, i+1<side ? heights[at+1] : null);
            var north = Slope(j>0 ? heights[at-side] : null, j+1<side ? heights[at+side] : null);
            slopes[at] -= new Vector2(east,north);
        }
        return slopes;
    }
}
