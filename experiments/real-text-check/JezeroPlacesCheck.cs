using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PlanetaryExpeditions;

/// <summary>The opt-in Jezero catalogue: exact pinned positions, chart placement and picking. No window, no GPU.</summary>
internal static class JezeroPlacesCheck
{
    private const string PositionsSha="f7653b1e9f16a137fb33a29c023efb699c38e4d2aeff786c1c610e7d4540d6a6";
    private static readonly (int W,int H)[] Views=[(650,400),(1280,720),(1920,1080)];
    private static readonly MarsLocation Landing=new(18.4447,77.4508);

    public static void Run(Action<bool,string> check)
    {
        check(!JezeroPlaces.Enabled&&MarsReferenceMap.Sites.Count==4&&(int)MarsSite.BrightAngel==3,"Jezero places are off unless asked for, original stations keep their values");
        var before=Views.Select(v=>MarsReferenceMap.For(v.W,v.H)).ToArray();
        var c=CultureInfo.InvariantCulture;
        var lines=JezeroPlaces.All.Select((p,i)=>string.Join('|',(i+1).ToString(c),p.Id,p.Place.Latitude.ToString("R",c),p.Place.Longitude.ToString("R",c),p.Kind,p.UncertaintyMetres.ToString(c)));
        check(JezeroPlaces.All.Count==29&&JezeroPlaces.All.Select(p=>p.Id).Distinct().Count()==29&&
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',lines))))==PositionsSha,"29 places, positions, kinds and uncertainty match the pinned accepted catalogue");
        check(MarsReferenceMap.Sites.All(s=>JezeroPlaces.Find(s.Id)!.Place==s.Place),"the four original stations are not moved by the catalogue");
        check(JezeroPlaces.All.All(p=>(p.UncertaintyMetres>0)==(p.Kind is JezeroPlaceKind.ReliefReading or JezeroPlaceKind.Inferred or JezeroPlaceKind.ApproximateSector))&&
            JezeroPlaces.All.Where(p=>p.Kind==JezeroPlaceKind.ApproximateSector).Select(p=>p.Id).SequenceEqual([MarsSite.LandingGear,MarsSite.ValinorHills]),"unpublished precision is not invented; parachute and Ingenuity stay approximate sectors");
        check(JezeroPlaces.All.All(p=>JezeroPlaces.Details(p,true)[4].Contains("Non navigable")&&JezeroPlaces.Details(p,false)[4].Contains("Not navigable")&&
            JezeroPlaces.Details(p,true).Length==5),"every place says it is not a travel target");
        JezeroPlaces.Enabled=true;
        try
        {
            foreach(var (w,h) in Views)
            {
                var chart=MarsReferenceMap.For(w,h);
                var points=JezeroPlaces.All.Select(p=>(p.Id,At:chart.Point(p.Place)!.Value)).ToArray();
                check(points.All(p=>chart.Map.Contains(p.At))&&JezeroPlaces.All.All(p=>Vector2.Distance(MarsReferenceMap.Local(chart.LocationAt(chart.Point(p.Place)!.Value)),MarsReferenceMap.Local(p.Place))<.01f),$"all places inside the wider chart, inverse projection agrees {w}x{h}");
                check(chart.Point(Landing.Offset(-15100,0)) is null&&chart.Point(Landing.Offset(0,-1600)) is null&&chart.Point(new(double.NaN,0)) is null,"beyond the accepted frame nothing is clamped to a false point");
                var reached=new HashSet<MarsSite>();
                foreach(var p in points)
                {
                    var state=new LocationPopover();var badge=LocationPopover.Badge(LocationWorld.Mars,w);
                    state.Click(LocationWorld.Mars,w,h,new Vector2(badge.X+10,badge.Y+10));
                    for(int i=0;i<points.Length&&state.Selected!=p.Id;i++)state.Click(LocationWorld.Mars,w,h,p.At);
                    if(state.Selected==p.Id)reached.Add(p.Id);
                }
                check(reached.Count==29,$"every place can be selected, repeated clicks walk through tight groups {w}x{h}");
            }
        }
        finally{JezeroPlaces.Enabled=false;}
        check(Views.Select(v=>MarsReferenceMap.For(v.W,v.H)).SequenceEqual(before),"switching the catalogue off restores the original chart");
    }

    public static void Draw(RealText font,Action<bool,string> check,LocationDetailsSample sample,int otherHudVertices,MarsTopography? topography=null,string? preview=null)
    {
        var off=LocationDetailsOverlay.Build(sample,topography);
        JezeroPlaces.Enabled=true;
        try
        {
            foreach(var (w,h) in Views)
            {
                int most=0,numbered=29;bool bounded=true,apart=true;
                foreach(var id in JezeroPlaces.All.Select(p=>(MarsSite?)p.Id).Prepend(null))
                {
                    var view=sample with {Width=w,Height=h,Selected=id};
                    var mesh=LocationDetailsOverlay.Build(view,topography);
                    most=Math.Max(most,mesh.Length);
                    bounded&=mesh.All(v=>v.Normal==Vector3.Zero&&v.Position.X>=0&&v.Position.X<=w&&v.Position.Y>=0&&v.Position.Y<=h);
                    var chart=MarsReferenceMap.For(w,h);
                    var labels=JezeroPlaces.Labels(chart,(t,s)=>font.Layout(t,s).Width,id,font.IsFrench,[]);
                    numbered=Math.Min(numbered,labels.Count);
                    apart&=labels.All(a=>labels.All(b=>a.Id==b.Id||a.Box.X>=b.Box.X+b.Box.Width||b.Box.X>=a.Box.X+a.Box.Width||a.Box.Y>=b.Box.Y+b.Box.Height||b.Box.Y>=a.Box.Y+a.Box.Height))&&
                        (id is null||labels.Any(l=>l.Id==id));
                    if(preview is not null&&w!=1920&&(id is null or MarsSite.CheyavaFalls or MarsSite.LandingGear))
                        LocationPreview.Write(Path.Combine(preview,$"jezero-{(font.IsFrench?"fr":"en")}-{w}-{id?.ToString()??"none"}.png"),mesh,w,h);
                }
                Console.WriteLine($"JEZERO PLACES {w}x{h}: at most {most} vertices, {JezeroPlaces.HudCapacity-most-otherHudVertices} left in the shared budget, at least {numbered} of 29 labels");
                check(bounded&&most+otherHudVertices<=JezeroPlaces.HudCapacity,$"every selection fits its panel and the shared HUD vertex budget {w}x{h}");
                check(apart&&numbered==29,$"all 29 markers are numbered, no label covers another {w}x{h}");
            }
        }
        finally{JezeroPlaces.Enabled=false;}
        check(LocationDetailsOverlay.Build(sample,topography).SequenceEqual(off),"catalogue off: the original card is unchanged");
    }
}
