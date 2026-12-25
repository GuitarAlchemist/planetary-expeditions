using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>The coupon's stereo surface as a sector of the ordinary scene.</summary>
internal sealed partial class Sol3Coupon
{
    /// <summary>
    /// Sets the surface on the terrain, ahead of where the stage starts. ILLUSTRATIVE PLACE: the patch's own position
    /// and north are not known, so this is a choice of the scene and not a georeference.
    /// </summary>
    public (Stage Stage, MeasuredSector Sector) PlaceIn(Stage stage, int groundVertices, Func<float, float, float?> drawnGround, CouponPaint paint, Func<Vector2,long?>? nativePlane = null, Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>>? nativeTriangles = null, bool margin = false,bool compactHud=false)
    {
        const float ahead = 4; // metres
        var start = new Vector2(stage.Eye.X, -stage.Eye.Z);
        var forward = Vector2.Normalize(new Vector2(stage.Target.X, -stage.Target.Z) - start);
        var sector = Sector(new(start + (forward * ahead), forward), drawnGround, paint);
        if (nativePlane is not null && nativeTriangles is not null) sector.AddBeauty(nativePlane,nativeTriangles,paint==CouponPaint.Provenance,margin);
        var mesh = sector.BuildMesh(sector.Beauty is not null);
        return (stage with
        {
            Contact = sector,
            Ground = sector.Ground,
            BuildMesh = marker =>
            {
                var labels = new List<Vertex>();
                // The compact legend is drawn by the existing HUD overlay instead.
                // Always retain the exact diagnostic/default labels otherwise.
                if(!(compactHud&&paint==CouponPaint.Material&&sector.Beauty?.Margin is not null))
                {
                    Geometry.AddLabel(labels, "SOL 3 SECTOR: PLACE IS ILLUSTRATIVE, NOT MAPPED", row: 5);
                    Geometry.AddLabel(labels, "BLACK: NOT SEEN BY THE ROVER. COLOURS ASSUMED", row: 6);
                    if (sector.Beauty is not null) Geometry.AddLabel(labels,"HYPOTHETICAL EXTERIOR: VISUAL ONLY, CONTACT UNCHANGED",row:7);
                    if (sector.Beauty?.Margin is not null) Geometry.AddLabel(labels,paint==CouponPaint.Provenance?"VIOLET: HYPOTHETICAL; MARGIN CONTACT UNKNOWN":"HYPOTHETICAL MARGIN: CONTACT STILL UNKNOWN",row:8);
                }
                return sector.AddTo(stage.BuildMesh(marker), groundVertices, mesh, labels, paintExterior: sector.Beauty is not null && paint == CouponPaint.Material);
            },
        }, sector);
    }

    internal MeasuredSector Sector(SectorPlacement place, Func<float, float, float?> drawnGround, CouponPaint paint)
    {
        var seen = new List<bool>();
        // Back from the renderer's axes to x right, y ahead, z up.
        var surface = BuildStereoGround(paint, out _, seen);
        for (var i = 0; i < surface.Length; i++)
        {
            static Vector3 Own(Vector3 v) => new(v.X, -v.Z, v.Y);
            surface[i] = surface[i] with { Position = Own(surface[i].Position), Normal = Own(surface[i].Normal) };
        }

        var stone = Enumerable.Range(0, Columns * Rows).Select(i => Mask.At(i) == CouponShape.Raised).ToArray();
        return new(surface, [.. seen], WholeBlocks(), stone, Columns, Rows, new(_points[0].X, _points[0].Y), place, drawnGround);
    }
}
