// Checks the opt-in real text on the CPU: the installed font, FreeType and the quads it makes. No window, no GPU.
using System.Numerics;
using PlanetaryExpeditions;

string[] labels =
[
    "SYNTHETIC TEST PATCH", "NOT MARS TERRAIN", "JEZERO HIRISE TERRAIN", "POST AT LANDING SITE",
    "COLOR SKY SUN ASSUMED", "DISTANT TERRAIN USGS", "CAMERA NOT REGISTERED",
];
var actions = ExploreLabels.JezeroChoices(true,true,true,true).ToArray();
const int size = 28;

void Check(bool passed, string name)
{
    if (!passed) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
}

List<Vertex> Label(string text, int row = 0)
{
    var mesh = new List<Vertex>();
    Geometry.AddLabel(mesh, text, row);
    return mesh;
}

var landing = new MarsLocation(18.4447, 77.4508);
Check(landing.Offset(0,0) == landing, "globe origin does not move");
Check(Math.Abs(landing.Offset(100,0).Longitude - 77.4525784) < 1e-7, "globe east 100m");
Check(Math.Abs(landing.Offset(0,100).Latitude - 18.4463871) < 1e-7, "globe north 100m");
// NASA public waypoint 3_386 -> 3_578, Sol 15/16: dist_m 27.431 m.
// The Mars-frame bearing witness (71.756 deg) is not the rover body yaw.
var waypoint = new MarsLocation(18.44513505, 77.45103403);
const double waypointDistance = 27.431;
var waypointBearing = 71.756 * Math.PI / 180;
var waypointEnd = waypoint.Offset(waypointDistance * Math.Sin(waypointBearing), waypointDistance * Math.Cos(waypointBearing));
Check(Math.Abs(waypointEnd.Latitude - 18.44527990) < 5e-7 && Math.Abs(waypointEnd.Longitude - 77.45149726) < 5e-7,
    "NASA waypoint distance remains Mars-scale despite Earth CRS tag");
Check(Vector2.Distance(landing.Project()!.Value,new(-.206116f,-.316389f)) < 1e-6f, "signed Jezero marker on schematic");
Check(new MarsLocation(0,270).Project() is null, "far hemisphere is not falsely marked");
Check(MarsLocation.Heading(-Vector3.UnitZ)==0 && MarsLocation.Heading(Vector3.UnitX)==90 &&
    MarsLocation.Heading(Vector3.UnitZ)==180 && MarsLocation.Heading(-Vector3.UnitX)==270, "cardinal headings");
var globe = MarsHudSample.Create(1280,720,landing,new(10,50,-20),Vector3.UnitX,true,false)!.Value;
Check(globe.East==10 && globe.North==20 && globe.Heading==90 && globe.Flight, "display tracks aircraft east north heading");
Check(MarsHudSample.Create(1280,720,null,Vector3.Zero,Vector3.UnitX,false,false) is null &&
    MarsHudSample.Create(1280,720,landing,Vector3.Zero,Vector3.UnitX,false,true) is null &&
    MarsHudSample.Create(320,240,landing,Vector3.Zero,Vector3.UnitX,false,false) is null,
    "no false pin on nongeoreferenced or obscured or small views");

var details=new LocationPopover();
var click=LocationPopover.Pixels(new(600,40),640,360,1280,720);
Check(click == new Vector2(1200,80),"location click maps window DPI to framebuffer");
Check(!details.Dismiss()&&!details.Click(LocationWorld.Mars,1280,720,new Vector2(400,300)),"closed popover leaves escape and non-HUD clicks unconsumed");
Check(details.Click(LocationWorld.Mars,1280,720,click)&&details.Open,"click on Mars globe opens details");
Check(details.Click(LocationWorld.Mars,1280,720,new Vector2(100,250))&&details.Open,"inside details panel stays open");
Check(details.Click(LocationWorld.Mars,1280,720,new Vector2(1100,500))&&!details.Open,"outside click dismisses details");
Check(details.Click(LocationWorld.Mars,1280,720,click)&&details.Dismiss()&&!details.Dismiss(),"Escape consumes only the open panel");
details.Click(LocationWorld.Mars,1280,720,click);details.Sync(LocationWorld.Phobos);
Check(!details.Open,"planet change dismisses Mars details");
Check(details.Click(LocationWorld.Phobos,1280,720,new Vector2(1200,25))&&details.Open,"moon opens its body-specific badge");
Check(!details.Click(null,1280,720,click)&&!details.Open,"wheel/scope/unavailable view dismisses and does not consume input");
Check(!details.Click(LocationWorld.Mars,320,200,new Vector2(250,25))&&LocationPopover.Pixels(new(float.NaN,2),640,360,1280,720) is null,"tiny viewport/nonfinite pointer refused");

Check(CastEntry.Enabled("1",false)&&!CastEntry.Enabled("1",true)&&!CastEntry.Enabled(null,false)&&!CastEntry.Enabled("true",false),"cast exact opt-in only for interactive app, never hidden replay");
Check(CastEntry.CanOpen(true,true,false,false)&&!CastEntry.CanOpen(false,true,false,false)&&!CastEntry.CanOpen(true,false,false,false)&&
    !CastEntry.CanOpen(true,true,true,false)&&!CastEntry.CanOpen(true,true,false,true),"cast explicit interaction respects focus, quit and wheel");
Check(!CastEntry.BadgeVisible(true,false,false,false,false,1280,720),"badge needs real proportional font");
var installedChrome=CastEntry.FindChrome();
var chrome=installedChrome??Path.Combine(AppContext.BaseDirectory,"cast-test-fixture","chrome.exe");
if(installedChrome is null)
{
    Directory.CreateDirectory(Path.GetDirectoryName(chrome)!);
    File.WriteAllText(chrome,"CPU plan fixture only; never executed.");
}
foreach(bool french in new[]{false,true})
{
    var plan=CastEntry.Plan(chrome,AppContext.BaseDirectory,french);
    var uri=new Uri(plan.ArgumentList[1]);
    Check(!plan.UseShellExecute&&plan.FileName==chrome&&plan.ArgumentList.Count==2&&plan.ArgumentList[0]=="--new-window"&&uri.IsFile&&
        uri.LocalPath==Path.Combine(AppContext.BaseDirectory,"cast","cast-tab.html")&&uri.Query==(french?"?lang=fr":"?lang=en"),"cast plan exact Chrome and packaged local page only; no server or receiver args");
}
try{CastEntry.Plan(typeof(CastEntry).Assembly.Location,AppContext.BaseDirectory,false);throw new Exception("wrong exe accepted");}
catch(InvalidDataException){Console.WriteLine("PASS non-Chrome executable rejected");}
try{CastEntry.Plan(chrome,Path.Combine(AppContext.BaseDirectory,"cast-test-missing"),false);throw new Exception("missing page accepted");}
catch(InvalidDataException){Console.WriteLine("PASS missing local page rejected");}
var sourceSites=MarsReferenceMap.Sites;
Check(sourceSites.Count==4&&MarsReferenceMap.Find(MarsSite.BrightAngel)!.Place==new MarsLocation(18.495206299,77.303912826)&&
      MarsReferenceMap.Find(MarsSite.EnchantedLake)!.Place==new MarsLocation(18.450566324,77.401422188)&&
      MarsReferenceMap.Find(MarsSite.TurquoiseBay) is {Place:var bay,Station:"RMC 46_0 waypoint",Sol:933,IsWaypoint:true}&&bay==new MarsLocation(18.48871464,77.34704342),
      "map uses four exact documented reference stations, no invented coordinates");
var extent=MarsReferenceMap.Local(sourceSites[3].Place);
Check(extent.X is < -8100 and > -8500 && extent.Y is >2900 and <3100,"map west/north metric extent uses Mars radius not Earth");
foreach(var (w,h) in new[]{(650,400),(1280,720),(1920,1080)})
{
    var chart=MarsReferenceMap.For(w,h);
    var locations=sourceSites.Select(p=>chart.Point(p.Place)!.Value).ToArray();
    Check(locations.All(chart.Map.Contains)&&locations.Select(p=>p.X).SequenceEqual(locations.Select(p=>p.X).OrderDescending())&&
          locations[3].Y<locations[0].Y&&locations[2].Y<locations[1].Y,$"map is north-up with distinct west-to-east reference positions {w}x{h}");
    var overlap=MarsReferenceMap.ObserverAt(chart,sourceSites[0].Place)!.Value;
    Check(overlap.Displaced&&overlap.Exact==locations[0]&&chart.Map.Contains(overlap.Icon),"coincident observer uses a distinct icon with leader to exact reference point");
    var observer=chart.Point(sourceSites[0].Place.Offset(100,100))!.Value;
    Check(observer.X>locations[0].X&&observer.Y<locations[0].Y&&MathF.Abs(Vector2.Distance(observer,locations[0])-MathF.Sqrt(2)*100*chart.PixelsPerMetre)<.01f,
        "observer moves in the same north-up Mars chart");
    Check(chart.Point(new MarsLocation(0,0)) is null&&chart.Point(new MarsLocation(double.NaN,0)) is null,"off-chart or invalid observer is not clamped to a false map point");
    var state=new LocationPopover();
    var badge=LocationPopover.Badge(LocationWorld.Mars,w);
    Check(state.Click(LocationWorld.Mars,w,h,new Vector2(badge.X+10,badge.Y+10))&&state.Open,"map opens from existing globe");
    foreach(var site in sourceSites)
        Check(state.Click(LocationWorld.Mars,w,h,chart.Point(site.Place))&&state.Selected==site.Id,$"select {site.Name} marker, no scene command");
    Check(state.Click(LocationWorld.Mars,w,h,new Vector2(chart.Map.X+1,chart.Map.Y+1))&&state.Selected is null&&state.Open,"blank map space deselects without dismissing");
    state.Click(LocationWorld.Mars,w,h,locations[0]);
    state.Sync(LocationWorld.Phobos);
    Check(!state.Open&&state.Selected is null,"moon switch clears station selection and has no map");
}
JezeroPlacesCheck.Run(Check);
Environment.SetEnvironmentVariable(MarsTopography.Variable,null);
Check(MarsTopography.FromEnvironment() is null,"map topography off unless explicit local source");
var plane=new float[]{10,12,14,16};
Check(MarsTopography.Bilinear(plane,2,2,.25,.75)==13.5f&&MarsTopography.Bilinear(plane,2,2,0,0)==10,"north-west raster rows and columns interpolate directionally");
plane[2]=MarsTopography.NoData;
Check(MarsTopography.Bilinear(plane,2,2,.5,.5) is null&&MarsTopography.Bilinear(plane,2,2,-.001,0) is null&&MarsTopography.Bilinear(plane,2,2,0,1) is null&&MarsTopography.Bilinear(plane,2,2,double.NaN,0) is null,
    "NoData, outside and nonfinite raster queries abstain, never clamp or invent data");
MarsTopography? topography=null;
string? topoPreview=null;
if(args is ["--topography-preview",var output,var source])
{
    topography=MarsTopography.Load(source);
    topoPreview=output;
    var stats=topography.Statistics();
    Check(stats.Count==2413152&&stats.Missing==0&&Math.Abs(stats.Min+2710.70f)<.01f&&Math.Abs(stats.Max+1515.54f)<.01f,$"original CTX complete raster: {stats}");
    // Independent overlap-pilot report from original source, not from the distant blended grid.
    Check(Math.Abs(topography.Elevation(landing)!.Value-(-2567.15f))<.06f,"native CTX elevation near landing matches independent overlap report");
    Check(Math.Abs(topography.Elevation(landing.Offset(-2378,557))!.Value-(-2545.93f))<1&&
        Math.Abs(topography.Elevation(landing.Offset(-8479,314))!.Value-(-2019.80f))<1,"native CTX western fan/rim elevation and north-west coordinates match report");
    Check(topography.Elevation(new MarsLocation(0,0)) is null&&topography.Elevation(new MarsLocation(double.NaN,0)) is null,"uncovered geographic positions are not extrapolated");
    try{MarsTopography.Load(typeof(MarsTopography).Assembly.Location);throw new Exception("accepted wrong source");}
    catch(InvalidDataException){ Console.WriteLine("PASS wrong source layout refused"); }
    Environment.SetEnvironmentVariable(MarsTopography.Variable,typeof(MarsTopography).Assembly.Location);
    Check(MarsTopography.FromEnvironment() is null,"bad opt-in source falls back to schematic map");
    Environment.SetEnvironmentVariable(MarsTopography.Variable,null);
    foreach(var (w,h) in new[]{(650,400),(1280,720),(1920,1080)})
    {
        var projection=MarsReferenceMap.For(w,h);
        Check(sourceSites.All(site=>Vector2.Distance(MarsReferenceMap.Local(projection.LocationAt(projection.Point(site.Place)!.Value)),MarsReferenceMap.Local(site.Place))<.005f),"map topography and marker projection share inverse Mars coordinates");
        var mesh=topography.Mesh(projection);
        if(w==1280)Check(topography.HasContours,"native interpolated elevation contour layer present");
        Check(mesh.Length is >10000 and <=17688&&mesh.All(v=>v.Position.X>=projection.Map.X&&v.Position.X<=projection.Map.X+projection.Map.Width&&v.Position.Y>=projection.Map.Y&&v.Position.Y<=projection.Map.Y+projection.Map.Height&&v.Normal==Vector3.Zero&&v.Color.X>=0&&v.Color.X<=1)&&
            mesh.Select(v=>v.Color).Distinct().Count()>100&&ReferenceEquals(mesh,topography.Mesh(projection)),"bounded deterministic, cached hillshade mesh in same chart extent");
    }
}
if(topography is not null)
{
    var chart=MarsReferenceMap.For(1280,720);
    Check(topography.Mesh(chart with {Center=chart.Center+new Vector2(100000,100000)}).Length==0&&!topography.HasContours,"uncovered map has no invented shading or contour lines");
}
var detailsMars=LocationDetailsSample.Create(LocationWorld.Mars,1280,720,true,landing,new(10,2,-20),Vector3.UnitX,"view",new(13,0,-24),new(10,0,-20))!;
var detailsMoon=LocationDetailsSample.Create(LocationWorld.Phobos,1280,720,true,landing,Vector3.Zero,Vector3.UnitY,"view",new(13,0,-24),new(10,0,-20))!;
Check(detailsMars.Location==landing.Offset(10,20)&&detailsMars.Heading==90&&detailsMars.RoverMetres==5&&detailsMars.HeliMetres==0,"Mars approximate position, heading and same-frame model ranges");
Check(detailsMars.Lines().Any(l=>l.Contains("Bright Angel"))&&detailsMars.Lines().Any(l=>l.Contains("Enchanted Lake"))&&!detailsMars.Lines().Any(l=>l.Contains("Neretva")),"registered reference sites, conflicting Neretva not presented");
Check(detailsMoon.Location is null&&detailsMoon.Heading is null&&detailsMoon.RoverMetres is null&&detailsMoon.HeliMetres is null&&!detailsMoon.Lines().Any(l=>l.Contains("Bright Angel")),"moon body-local details never use Mars coordinates, heading unavailable at vertical");
Check(LocationDetailsSample.Create(LocationWorld.Mars,1280,720,true,null,Vector3.Zero,Vector3.UnitX,"view") is null&&
    LocationDetailsSample.Create(LocationWorld.Mars,1280,720,true,new(double.NaN,0),Vector3.Zero,Vector3.UnitX,"view") is null,"invalid or missing Mars georeference refuses card");
Check(LocationDetailsSample.Create(LocationWorld.Mars,1280,720,false,landing,Vector3.Zero,Vector3.UnitX,"view") is null,"closed Mars globe uses no new mesh");
// Off: the block letters, dot for dot.
Environment.SetEnvironmentVariable(RealText.EnabledVariable, null);
Check(RealText.FromEnvironment() is null && RealText.Active is null && Geometry.LabelWriter is null, "off unless asked for");
var blocks = labels.Select(text => Label(text)).ToArray();
Check(labels.Zip(blocks).All(pair => pair.Second.Count == pair.First.Where(c => c != ' ').Sum(c => Geometry.Glyph(c).Count(dot => dot == '1')) * 6),
    "off draws one quad per dot of the block letters");
Check(blocks[3][0].Position == new Vector3(25, 25, 0), "off keeps the label's place");
var blockWheel = ExploreOverlay.Build(1280, 720, actions, selected: 2);
Check(blockWheel.Select(v => v.Color).Distinct().Count() == 6,
    "block letter fallback uses the six flat lacquer / gilt ring colours");
Check(blockWheel.All(v => v.Normal == Vector3.Zero), "ring geometry stays on the unlit label path");
foreach (var (width,height) in new[] {(1280,720),(540,320),(600,800)})
{
    var mesh = ExploreOverlay.Build(width,height,actions,selected:2);
    var outer = ExploreRing.For(width,height).Outer;
    var center = new Vector2(width*.5f,height*.5f);
    Check(mesh.All(v=>Vector2.Distance(new(v.Position.X,v.Position.Y),center)<=outer+1),
        $"block ring fits within its declared radius at {width}x{height}");
    Check(mesh.SequenceEqual(ExploreOverlay.Build(width,height,actions,selected:2)),
        $"block ring is deterministic at {width}x{height}");
}

// Asked for, but the font is missing or is not a font: say so and keep the block letters.
Environment.SetEnvironmentVariable(RealText.EnabledVariable, "1");
Environment.SetEnvironmentVariable(RealText.FontVariable, Path.Combine(AppContext.BaseDirectory, "no-such-font.ttf"));
Check(RealText.FromEnvironment() is null && Label(labels[0]).SequenceEqual(blocks[0]), "a missing font falls back to the block letters");
Environment.SetEnvironmentVariable(RealText.FontVariable, typeof(RealText).Assembly.Location);
Check(RealText.FromEnvironment() is null && Label(labels[0]).SequenceEqual(blocks[0]), "a file that is not a font falls back too");
Environment.SetEnvironmentVariable(RealText.FontVariable, null);

if (!File.Exists(RealText.DefaultFont))
{
    Console.Error.WriteLine($"NOT_MEASURED: {RealText.DefaultFont} is not installed, so nothing below was checked.");
    return 3;
}

using (var text = RealText.FromEnvironment() ?? throw new Exception("FAIL the installed font does not open"))
{
    TvHudCheck.Run(text,Check);
    JezeroPlacesCheck.Draw(text,Check,detailsMars,MarsGlobeOverlay.Build(globe).Length+CompactSectorHud.Build(1280,720).Length+CastEntry.BuildBadge(1280,720).Length,topography,topoPreview);
    foreach(var sample in new[]{detailsMars,detailsMoon,detailsMars with {Width=650,Height=400},detailsMoon with {World=LocationWorld.Deimos,Width=650,Height=400}})
    {
        var card=LocationDetailsOverlay.Build(sample);
        if(sample.World==LocationWorld.Mars) Check(!card.SequenceEqual(LocationDetailsOverlay.Build(sample with {Selected=MarsSite.BrightAngel})), "selected station changes map detail mesh");
        Check(card.Length is >0 and <49152&&card.All(v=>v.Normal==Vector3.Zero&&v.Position.X>=0&&v.Position.X<=sample.Width&&v.Position.Y>=0&&v.Position.Y<=sample.Height)&&
              card.SequenceEqual(LocationDetailsOverlay.Build(sample)),$"location panel actual Segoe geometry bounded/deterministic {sample.World} {sample.Width}x{sample.Height} ({card.Length} vertices)");
    }
    Check(LocationDetailsOverlay.Build(detailsMars).Length+MarsGlobeOverlay.Build(globe).Length+CompactSectorHud.Build(1280,720).Length<=98304,"globe, large location panel and sector legend fit the shared vertex budget");
    Check(LocationDetailsOverlay.Build(detailsMoon with {Open=false}).Length>0,"closed moon has a clickable body badge, no Mars globe");
    if(args is ["--location-preview",var preview])
    {
        const int width=650,height=400;
        var mars=detailsMars with {Width=width,Height=height};
        var moon=detailsMoon with {Width=width,Height=height};
        LocationPreview.Write(Path.Combine(preview,"mars-details.png"),[..MarsGlobeOverlay.Build(globe with {Width=width,Height=height}),..LocationDetailsOverlay.Build(mars)],width,height);
        LocationPreview.Write(Path.Combine(preview,"mars-selected.png"),[..MarsGlobeOverlay.Build(globe with {Width=width,Height=height}),..LocationDetailsOverlay.Build(mars with {Selected=MarsSite.BrightAngel})],width,height);
        LocationPreview.Write(Path.Combine(preview,"phobos-details.png"),LocationDetailsOverlay.Build(moon),width,height);
        Console.WriteLine("PASS CPU diagrams from actual unlit HUD geometry (not Vulkan pixels)");
    }
    if(topography is not null)
    {
        foreach(var sample in new[]{detailsMars,detailsMars with {Width=650,Height=400},detailsMars with {Width=1920,Height=1080}})
        {
            var a=LocationDetailsOverlay.Build(sample);
            var b=LocationDetailsOverlay.Build(sample,topography);
            Check(!a.SequenceEqual(b)&&b.Length<49152&&b.All(v=>v.Position.X>=0&&v.Position.X<=sample.Width&&v.Position.Y>=0&&v.Position.Y<=sample.Height)&&b.SequenceEqual(LocationDetailsOverlay.Build(sample,topography)),"measured background changes only open map, bounded/deterministic " + sample.Width);
            Check(LocationDetailsOverlay.Build(sample with {Open=false}).SequenceEqual(LocationDetailsOverlay.Build(sample with {Open=false},topography)),"topography off closed exact");
        }
        Check(LocationDetailsOverlay.Build(detailsMoon).SequenceEqual(LocationDetailsOverlay.Build(detailsMoon,topography)),"no Mars topography on lunar details");
        Check(LocationDetailsOverlay.Build(detailsMars,topography).Length+MarsGlobeOverlay.Build(globe).Length+CompactSectorHud.Build(1280,720).Length<98304,"topography fits actual HUD vertex budget");
        const int width=1280,height=720;
        var selected=detailsMars with {Selected=MarsSite.BrightAngel};
        LocationPreview.Write(Path.Combine(topoPreview!,"before.png"),[..MarsGlobeOverlay.Build(globe),..LocationDetailsOverlay.Build(selected)],width,height);
        LocationPreview.Write(Path.Combine(topoPreview!,"after.png"),[..MarsGlobeOverlay.Build(globe),..LocationDetailsOverlay.Build(selected,topography)],width,height);
    }
    foreach(var (w,h) in new[]{(650,400),(1280,720),(1920,1080)})
    {
        var rect=CastEntry.Badge(w);
        var mesh=CastEntry.BuildBadge(w,h);
        Check(CastEntry.BadgeVisible(true,false,false,false,false,w,h)&&!CastEntry.BadgeVisible(false,false,false,false,false,w,h)&&
            !CastEntry.BadgeVisible(true,true,false,false,false,w,h)&&!CastEntry.BadgeVisible(true,false,true,false,false,w,h)&&
            !CastEntry.BadgeVisible(true,false,false,true,false,w,h)&&!CastEntry.BadgeVisible(true,false,false,false,true,w,h)&&
            mesh.Length is >0 and <8192&&mesh.All(v=>v.Position.X>=rect.X&&v.Position.X<=rect.X+rect.Width&&v.Position.Y>=rect.Y&&v.Position.Y<=rect.Y+rect.Height&&v.Normal==Vector3.Zero)&&
            rect.Y>LocationPopover.Badge(LocationWorld.Mars,w).Y+LocationPopover.Badge(LocationWorld.Mars,w).Height&&
            rect.X>LocationPopover.Card(LocationWorld.Mars,w,h).X+LocationPopover.Card(LocationWorld.Mars,w,h).Width&&mesh.SequenceEqual(CastEntry.BuildBadge(w,h)),"Cast badge real text fit, clear of globe and opened map, mode guarded");
    }
    Check(CastEntry.BuildBadge(320,200).Length==0&&!CastEntry.BadgeVisible(true,false,false,false,false,320,200),"small viewport no clickable Cast badge");
    if(args is ["--cast-preview",var castPreview])
        LocationPreview.Write(Path.Combine(castPreview,"cast-entry-en.png"),[..CastEntry.BuildBadge(1280,720),..MarsGlobeOverlay.Build(globe),..LocationDetailsOverlay.Build(detailsMars)],1280,720);
    var globeMesh = MarsGlobeOverlay.Build(globe);
    Check(globeMesh.Length is > 0 and < 32768 && globeMesh.All(v => v.Normal==Vector3.Zero &&
        v.Position.X>=0 && v.Position.X<1280 && v.Position.Y>=0 && v.Position.Y<720),"globe uses bounded unlit screen geometry");
    Check(globeMesh.SequenceEqual(MarsGlobeOverlay.Build(globe)), "globe replay is deterministic");
    Check(!globeMesh.SequenceEqual(MarsGlobeOverlay.Build(globe with { East=100,Heading=180 })), "location and heading alter HUD");
    Check(CompactSectorHud.Enabled("1",true,true,false)&&
        new string?[]{null,"0","true"," 1"}.All(flag=>!CompactSectorHud.Enabled(flag,true,true,false))&&
        !CompactSectorHud.Enabled("1",true,true,true)&&!CompactSectorHud.Enabled("1",true,false,false)&&
        !CompactSectorHud.Enabled("1",false,true,false),"compact sector legend only on exact beauty/margin opt-in, never provenance/default");
    foreach(var (w,h) in new[]{(1280,720),(540,200),(1920,1080),(600,800)})
    {
        var panel=CompactSectorHud.Build(w,h);
        var minX=panel.Min(v=>v.Position.X);var maxX=panel.Max(v=>v.Position.X);
        var minY=panel.Min(v=>v.Position.Y);var maxY=panel.Max(v=>v.Position.Y);
        Check(panel.Length>0&&panel.Length<32768&&panel.Length+globeMesh.Length<65536&&panel.All(v=>v.Normal==Vector3.Zero)&&
            minX>=0&&minY>=102&&maxX==w-10&&maxY==h-10&&maxY-minY==86&&maxX-minX<340,
            $"compact real-font legend bounds {minX}/{minY}–{maxX}/{maxY} at {w}x{h}, separate from existing top HUD ({panel.Length} panel + {globeMesh.Length} globe vertices)");
        var textVertices=panel.AsSpan(0,panel.Length-12);
        Check(textVertices.ToArray().All(v=>v.Position.X>minX&&v.Position.X<maxX&&v.Position.Y>minY&&v.Position.Y<maxY)&&
            panel.SequenceEqual(CompactSectorHud.Build(w,h)),
            $"all glyphs within opaque background and exact same text replay {w}x{h}");
    }
    Check(CompactSectorHud.Lines.All(line=>text.Layout(line.Text,line.Size).Missing==0)&&
        CompactSectorHud.Lines.Length==5&&CompactSectorHud.Lines.Select(l=>l.Text).SequenceEqual(new[]{
            "SOL 3 \u2022 illustrative placement","Measured geometry / assumed color","Black = unknown / unseen by rover",
            "Hypothetical margin \u2022 contact unknown","Exterior visual only \u2022 contact unchanged"}),
        "real Segoe glyphs include explicit illustrated placement, assumed color, unknown and contact limitations");
    var oldSectorLabels=new List<Vertex>();
    text.AddLabel(oldSectorLabels,"SOL 3 SECTOR: PLACE IS ILLUSTRATIVE, NOT MAPPED",5);
    text.AddLabel(oldSectorLabels,"BLACK: NOT SEEN BY THE ROVER. COLOURS ASSUMED",6);
    text.AddLabel(oldSectorLabels,"HYPOTHETICAL EXTERIOR: VISUAL ONLY, CONTACT UNCHANGED",7);
    text.AddLabel(oldSectorLabels,"HYPOTHETICAL MARGIN: CONTACT STILL UNKNOWN",8);
    Console.WriteLine($"OLD SECTOR LABEL BOUNDS: {oldSectorLabels.Min(v=>v.Position.X)},{oldSectorLabels.Min(v=>v.Position.Y)}..{oldSectorLabels.Max(v=>v.Position.X)},{oldSectorLabels.Max(v=>v.Position.Y)}");
    int Width(string s, int at = size) => text.Layout(s, at).Width;
    TextGlyph One(string s, int at = size) => text.Layout(s, at).Glyphs.Single().Glyph;

    Check(text.Translate(labels[0]) == labels[0], "English by default");
    Check(Width("IIII") * 2 < Width("WWWW"), "letters have their own widths");
    Check(One("E").Coverage.Any(c => c is > 0 and < 255), "the coverage has soft edges");

    var (plain, accented) = (One("E"), One("É"));
    Check(plain.Index != 0 && accented.Index != 0 && plain.Index != accented.Index, "E and É are two glyphs");
    Check(accented.Top > plain.Top && accented.Rows > plain.Rows, "É stands taller than E");
    Check(One("E\u0301") == accented, "E with a combining accent is É");

    Check(One(" ") is { Index: not 0, Rows: 0, Advance: > 0 }, "a space draws nothing and takes room");
    Check(Width("A B") > Width("AB") && Width("A  B") > Width("A B"), "each space widens the text");

    var digits = "0123456789".Select(d => One(d.ToString())).ToArray();
    Check(digits.All(d => d.Index != 0 && d.Rows > 0) && digits.Select(d => d.Index).Distinct().Count() == 10, "ten different digits");
    Check(digits.Select(d => d.Advance).Distinct().Count() == 1, "digits line up in columns");

    if (text.HasKerning)
    {
        const int large = 64; // FreeType scales kerning down at small sizes
        string[] pairs = ["AV", "To", "Va", "LT"];
        Check(pairs.Any(p => Width(p, large) < (One(p[..1], large).Advance + One(p[1..], large).Advance) / 64), "a kerned pair is tighter than its two letters");
    }
    else
    {
        Console.WriteLine("NOT_MEASURED: kerning, this font has no 'kern' table.");
    }

    var unknown = text.Layout("A中", size); // a Chinese character Segoe UI does not have
    Check(unknown.Missing == 1 && unknown.Glyphs[1].Glyph is { Index: 0, Rows: > 0, Advance: > 0 }, "a missing character is counted and drawn as the font's missing glyph");
    Check(text.Layout("AÉ 09", size).Missing == 0, "characters the font has are not counted as missing");

    var first = text.Layout("TERRAIN", size);
    var before = text.Rasterized;
    Check(ReferenceEquals(first, text.Layout("TERRAIN", size)), "the same text is laid out once");
    text.Layout("RETRAIN", size);
    Check(text.Rasterized == before, "another text with the same letters draws no glyph again");
    for (var i = 0; i < 2000; i++)
    {
        text.Layout($"{i}", 10 + (i % 40));
    }

    Check(text.CachedLayouts == RealText.LayoutLimit && text.CachedGlyphs == RealText.GlyphLimit, "both caches stop at their limit");
    Check(text.Layout("TERRAIN", size).Width == first.Width, "a forgotten text comes back the same");
    var names = new[] { "TERRAIN", "WIDE", "ÉTÉ", "A B", "0123456789" };
    var widths = names.Select(n => text.Layout(n, size).Width).ToArray();
    var matches = new bool[256];
    Parallel.For(0, matches.Length, i =>
    {
        var at = i % names.Length;
        var mesh = new List<Vertex>();
        text.AddLabel(mesh, names[at], 0);
        matches[i] = mesh.Count > 0 && text.Layout(names[at], size).Width == widths[at];
    });
    Check(matches.All(x => x), "parallel label and layout calls keep the same glyph widths");
    CheckScene(text, "English");
    if(args is not ["--location-preview",_] && args is not ["--topography-preview",_,_] && args is not ["--cast-preview",_]) WheelPortraitCheck.Run(args,text,Check);
}

Check(RealText.Active is null && Label(labels[0]).SequenceEqual(blocks[0]), "closing it brings the block letters back");
Check(ExploreOverlay.Build(1280, 720, actions, selected: 2).SequenceEqual(blockWheel), "and the block wheel");

Environment.SetEnvironmentVariable(RealText.LanguageVariable, "fr");
using (var text = RealText.FromEnvironment() ?? throw new Exception("FAIL the font does not open twice"))
{
    TvHudCheck.Run(text,Check);
    JezeroPlacesCheck.Draw(text,Check,detailsMars,MarsGlobeOverlay.Build(globe).Length+CompactSectorHud.Build(1280,720).Length+CastEntry.BuildBadge(1280,720).Length,topography,topoPreview);
    Check(LocationDetailsOverlay.Build(detailsMars).Length>0&&detailsMars.Lines(true).Any(l=>l.Contains("RÉFÉRENCE")),"French location details use real font/accents");
    if(topography is not null)
    {
        foreach(var (w,h) in new[]{(650,400),(1280,720),(1920,1080)})
            foreach(var marker in sourceSites)
            {
                var sample=detailsMars with {Width=w,Height=h,Selected=marker.Id};
                var mesh=LocationDetailsOverlay.Build(sample,topography);
                var total=mesh.Length+CastEntry.BuildBadge(w,h).Length+MarsGlobeOverlay.Build(globe with {Width=w,Height=h}).Length+(h<490?0:CompactSectorHud.Build(w,h).Length);
                Check(total<98304&&mesh.All(v=>v.Position.X>=0&&v.Position.X<=w&&v.Position.Y>=0&&v.Position.Y<=h),$"French topography {marker.Name} {w}x{h}: {total} vertices within actual combined budget");
            }
    }
    Check(CastEntry.BuildBadge(650,400).Length is >0 and <8192&&text.Layout("DIFFUSER TV / F10",13).Missing==0,"French cast badge uses same real font");
    if(args is ["--cast-preview",var castPreview]) LocationPreview.Write(Path.Combine(castPreview,"cast-entry-fr.png"),[..CastEntry.BuildBadge(1280,720),..MarsGlobeOverlay.Build(globe),..LocationDetailsOverlay.Build(detailsMars)],1280,720);
    Check(labels.Append("SELECT").All(l => text.Translate(l) != l), "every label has a French text");
    Check(text.Translate("CAMERA NOT REGISTERED") == "CAMÉRA NON RECALÉE", "French keeps its accents");
    Check(text.Translate(ExploreLabels.Name(ExploreAction.Drone))=="Ingenuity" && text.Translate(ExploreLabels.Name(ExploreAction.Rover))=="Perseverance" && text.Translate(ExploreLabels.Name(ExploreAction.Phobos))=="Phobos" && text.Translate(ExploreLabels.Name(ExploreAction.Deimos))=="Déimos", "French preserves proper robot/moon names and local accent");
    CheckScene(text, "French");
}

return 0;

// The labels and the wheel as the app builds them.
void CheckScene(RealText text, string language)
{
    var meshes = labels.Select(l => Label(l)).ToArray();
    Check(meshes.All(m => m.Count > 0 && m.Count % 6 == 0 && m.All(v => v.Normal == Vector3.Zero)), $"{language}: labels are whole quads on the label path");
    Check(meshes.All(m => m.All(v => v.Position == new Vector3(MathF.Round(v.Position.X), MathF.Round(v.Position.Y), 0))), $"{language}: labels lie on whole pixels");
    Check(meshes.All(m => m.Min(v => v.Position.X) >= 0 && m.Min(v => v.Position.Y) >= 0 && m.Max(v => v.Position.X) <= 540), $"{language}: labels fit the smallest window, 540 px wide");
    Check(meshes.Max(m => m.Max(v => v.Position.Y)) - meshes.Min(m => m.Min(v => v.Position.Y)) <= 32, $"{language}: rows 32 px apart do not touch");
    Check(labels.All(l => text.Layout(text.Translate(l), size).Missing == 0), $"{language}: the font has every label character");

    Check(actions.All(a => text.WheelWord(ExploreLabels.Name(a)).Width <= 110) && text.WheelWord("SELECT").Width <= 76, $"{language}: full names retain readable bounded width");
    var wheel = ExploreOverlay.Build(1280, 720, actions, selected: 2);
    Console.WriteLine($"TEXT MESH {language}: label vertices {meshes.Sum(m => m.Count)} vs {blocks.Sum(m => m.Count)} legacy; wheel vertices {wheel.Length} vs {blockWheel.Length} legacy");
    Check(wheel.Length % 6 == 0 && wheel.Select(v => v.Color).Distinct().Count() > 6, $"{language}: wheel letters have mixed edge colours");
}
