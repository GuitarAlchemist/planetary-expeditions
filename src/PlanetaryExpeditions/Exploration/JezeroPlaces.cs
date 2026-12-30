using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>How a position was obtained. None of these is the exact outcrop, and none grants a visit or a walk.</summary>
internal enum JezeroPlaceKind { RoverStop, Anchor, ReliefReading, Inferred, ApproximateSector }

internal sealed record JezeroPlace(MarsSite Id,string NameFr,string NameEn,MarsLocation Place,string Station,int Sol,
    JezeroPlaceKind Kind,int UncertaintyMetres,string SeeFr,string SeeEn)
{
    public string Name(bool french)=>french?NameFr:NameEn;
    public string See(bool french)=>french?SeeFr:SeeEn;
}

/// <summary>Opt-in descriptive catalogue of 29 places along the Perseverance traverse, drawn on the reference chart only.
/// Off unless PLANETARY_JEZERO_PLACES=1: then the four original stations and chart stay exactly as they were.
/// No terrain, collision, teleport, robot, object or route comes from this file. Rover stops are dated, never live.</summary>
internal static class JezeroPlaces
{
    public const string Variable="PLANETARY_JEZERO_PLACES";
    public const string CheckedDate="2026-12-28";
    /// <summary>The bytes of the read-only descriptive list these places were copied from. It is not in this repository.</summary>
    public const string SourceSha="c336803fb415315ebc4a7d9adc4e7db64a9c79286e3aacb871cff8d4a2742319";
    public static bool Enabled { get; internal set; }=Environment.GetEnvironmentVariable(Variable)=="1";
    /// <summary>Vertices kept for the whole Mars HUD when the catalogue is on. The renderer refuses to draw past its capacity.</summary>
    internal const int HudCapacity=163840;
    // Accepted for display only, in local approximate Mars metres from the landing waypoint.
    internal const float West=-15000,East=1400,South=-1500,North=4100;

    // Catalogue order, west along the traverse. The number on the chart is the position in this list.
    public static readonly IReadOnlyList<JezeroPlace> All=Array.AsReadOnly<JezeroPlace>(
    [
        new(MarsSite.Jezero,"Jezero","Jezero",new(18.44462715,77.45088572),"RMC 3_0",13,JezeroPlaceKind.RoverStop,0,
            "Départ de la route de Perseverance","Start of the Perseverance traverse"),
        new(MarsSite.WrightBrothersField,"Wright Brothers Field","Wright Brothers Field",new(18.44494,77.45102),"RMC 3_1398",58,JezeroPlaceKind.Inferred,10,
            "Terrain du premier vol d’Ingenuity","Field of the first Ingenuity flight"),
        new(MarsSite.VanZylOverlook,"Van Zyl Overlook","Van Zyl Overlook",new(18.44475241,77.45213981),"RMC 3_2046",64,JezeroPlaceKind.RoverStop,0,
            "Vue à 360° de 2,4 milliards de pixels","360° view of 2.4 billion pixels"),
        new(MarsSite.Rochette,"Rochette","Rochette",new(18.4307394,77.44436574),"RMC 7_0",198,JezeroPlaceKind.RoverStop,0,
            "Rocher de la première carotte réussie","Rock of the first successful core"),
        new(MarsSite.SouthSeitah,"Séítah sud","South Séítah",new(18.43270199,77.44128698),"RMC 7_1358",201,JezeroPlaceKind.RoverStop,0,
            "Crêtes en couches entre les dunes","Layered ridges between dunes"),
        new(MarsSite.LandingGear,"Parachute et coque","Parachute and backshell",new(18.4532,77.43052),"Ingenuity",414,JezeroPlaceKind.ApproximateSector,500,
            "Débris de l’atterrissage, vus par Ingenuity","Landing debris seen by Ingenuity"),
        new(MarsSite.Kodiak,"Kodiak","Kodiak",new(18.4396,77.4084),"HiRISE 1 m",57,JezeroPlaceKind.ReliefReading,20,
            "Butte isolée, reste du bord du delta","Lone butte, remnant of the delta edge"),
        new(MarsSite.EnchantedLake,"Enchanted Lake","Enchanted Lake",new(18.450566324,77.401422188),"SITE24",424,JezeroPlaceKind.Anchor,0,
            "Roches au pied du delta","Rocks at the foot of the delta"),
        new(MarsSite.WildcatSkinner,"Wildcat et Skinner","Wildcat and Skinner",new(18.45864728,77.40592495),"RMC 26_1222",518,JezeroPlaceKind.RoverStop,0,
            "Deux rochers proches, forés tous les deux","Two nearby rocks, both cored"),
        new(MarsSite.ThreeForks,"Three Forks","Three Forks",new(18.45337179,77.40844668),"RMC 32_1184",690,JezeroPlaceKind.RoverStop,0,
            "Dépôt de dix tubes d’échantillons","Depot of ten sample tubes"),
        new(MarsSite.Belva,"Belva","Belva",new(18.483,77.379),"HiRISE 1 m",772,JezeroPlaceKind.ReliefReading,30,
            "Cratère de 0,9 km ouvert dans le delta","0.9 km crater cut into the delta"),
        new(MarsSite.TurquoiseBay,"Turquoise Bay","Turquoise Bay",new(18.48871464,77.34704342),"RMC 46_0",933,JezeroPlaceKind.RoverStop,0,
            "Roche en place de l’unité de marge","Bedrock of the margin unit"),
        new(MarsSite.ValinorHills,"Valinor Hills","Valinor Hills",new(18.497263,77.322539),"Ingenuity",1035,JezeroPlaceKind.ApproximateSector,60,
            "Dernier terrain d’Ingenuity","Final airfield of Ingenuity"),
        new(MarsSite.NeretvaDunes,"Dunes de Neretva","Neretva dunes",new(18.49071077,77.31358973),"RMC 52_2638",1152,JezeroPlaceKind.RoverStop,0,
            "Lit d’une ancienne rivière, large de 400 m","Ancient river channel, 400 m wide"),
        new(MarsSite.MountWashburn,"Mount Washburn","Mount Washburn",new(18.4940858,77.31402642),"RMC 52_4312",1162,JezeroPlaceKind.RoverStop,0,
            "Butte de blocs et rocher clair Atoko Point","Boulder hill and pale Atoko Point rock"),
        new(MarsSite.BrightAngel,"Bright Angel","Bright Angel",new(18.495206299,77.303912826),"SITE53",1175,JezeroPlaceKind.Anchor,0,
            "Roches claires couvertes de billes","Pale rocks covered with small spheres"),
        new(MarsSite.CheyavaFalls,"Cheyava Falls","Cheyava Falls",new(18.49748444,77.30519089),"RMC 56_0",1219,JezeroPlaceKind.RoverStop,0,
            "Taches léopard, vie possible non prouvée","Leopard spots: possible life, unproven"),
        new(MarsSite.FreyaCastle,"Freya Castle","Freya Castle",new(18.48419406,77.30060365),"RMC 59_1914",1268,JezeroPlaceKind.RoverStop,0,
            "Galet rayé d’environ 20 cm","Striped cobble, about 20 cm"),
        new(MarsSite.FarawayRock,"Faraway Rock","Faraway Rock",new(18.47341899,77.29901009),"RMC 60_390",1282,JezeroPlaceKind.RoverStop,0,
            "Vue d’ensemble du cratère, à mi-pente","Crater overview from halfway up"),
        new(MarsSite.LookoutHill,"Lookout Hill","Lookout Hill",new(18.45752781,77.26852677),"RMC 64_0",1354,JezeroPlaceKind.RoverStop,0,
            "Premier regard par-dessus le rebord","First view over the crater rim"),
        new(MarsSite.WitchHazelHill,"Witch Hazel Hill","Witch Hazel Hill",new(18.4622302,77.25792795),"RMC 73_0",1500,JezeroPlaceKind.RoverStop,0,
            "Pente en couches et roches très anciennes","Layered slope and very old rocks"),
        new(MarsSite.Falbreen,"Falbreen","Falbreen",new(18.45248379,77.25295588),"RMC 74_0",1516,JezeroPlaceKind.RoverStop,0,
            "Ciel clair, collines visibles à 65 km","Clear sky, hills seen 65 km away"),
        new(MarsSite.Phippsaksla,"Phippsaksla","Phippsaksla",new(18.44741817,77.26444939),"RMC 79_488",1629,JezeroPlaceKind.RoverStop,0,
            "Bloc riche en fer, peut-être une météorite","Iron-rich block, possibly a meteorite"),
        new(MarsSite.Honeyguide,"Honeyguide","Honeyguide",new(18.42810251,77.2416316),"RMC 82_2866",1704,JezeroPlaceKind.RoverStop,0,
            "Grandes rides de sable aux crêtes nettes","Large sand ripples with sharp crests"),
        new(MarsSite.CrocodileBridge,"Crocodile Bridge","Crocodile Bridge",new(18.42759931,77.23515406),"RMC 83_0",1717,JezeroPlaceKind.RoverStop,0,
            "Vue à 360° à l’entrée de Lac de Charmes","360° view entering Lac de Charmes"),
        new(MarsSite.IdubiPanorama,"Idubi, panorama","Idubi panorama",new(18.42991144,77.22969208),"RMC 84_0",1764,JezeroPlaceKind.RoverStop,0,
            "Affleurements sombres, crêtes de blocs","Dark outcrops and boulder ridges"),
        new(MarsSite.Arathusa,"Arathusa","Arathusa",new(18.42772479,77.22666035),"RMC 87_0",1797,JezeroPlaceKind.RoverStop,0,
            "Rocher de l’autoportrait de mars 2026","Rock of the March 2026 selfie"),
        new(MarsSite.Arbot,"Arbot","Arbot",new(18.43180147,77.21831516),"RMC 87_4084",1822,JezeroPlaceKind.RoverStop,0,
            "Paysage rocheux balayé par le vent","Windswept rocky landscape"),
        new(MarsSite.IdubiSilica,"Idubi, roches claires","Idubi bright rocks",new(18.43559434,77.23322287),"RMC 93_0",2023,JezeroPlaceKind.RoverStop,0,
            "Rochers clairs, riches en silice hydratée","Bright rocks rich in hydrated silica"),
    ]);
    // Named on the chart when there is room; every other place shows its number and gives its name when selected.
    private static readonly MarsSite[] Named=[MarsSite.CheyavaFalls,MarsSite.Kodiak,MarsSite.LookoutHill,MarsSite.Belva,MarsSite.Jezero,MarsSite.ThreeForks];

    public static JezeroPlace? Find(MarsSite? id)=>All.FirstOrDefault(p=>p.Id==id);
    public static int Number(MarsSite id)
    {
        for(int i=0;i<All.Count;i++)if(All[i].Id==id)return i+1;
        return 0;
    }

    /// <summary>A repeated click on a tight group moves to its next place, so that no marker is unreachable.</summary>
    public static MarsSite? Pick(IReadOnlyList<(MarsSite Id,Vector2 At)> points,Vector2 click,MarsSite? current)
    {
        var near=points.Select(p=>(p.Id,Distance:Vector2.DistanceSquared(p.At,click))).Where(p=>p.Distance<=12*12)
            .OrderBy(p=>p.Distance).ThenBy(p=>p.Id).Select(p=>p.Id).ToArray();
        if(near.Length==0)return null;
        var at=current is {} id?Array.IndexOf(near,id):-1;
        return near[(at+1)%near.Length];
    }

    internal readonly record struct ChartLabel(MarsSite Id,string Text,Vector2 At,HudRect Box,int Size);

    /// <summary>Deterministic label places: no label covers another label or a marker. A label without room is left out.</summary>
    public static IReadOnlyList<ChartLabel> Labels(MarsReferenceMap.Projection chart,Func<string,int,int> width,MarsSite? selected,bool french,HudRect[] taken)
    {
        var points=All.Select(p=>(p.Id,At:chart.Point(p.Place)!.Value)).ToArray();
        var used=new List<HudRect>(taken);
        var labels=new List<ChartLabel>();
        var order=points.OrderBy(p=>p.Id==selected?-1:Array.IndexOf(Named,p.Id) is var n&&n>=0?n:Named.Length+Number(p.Id)).ToArray();
        foreach(var (id,at) in order)
        {
            var number=Number(id).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var name=number+" "+Find(id)!.Name(french);
            if((id==selected||chart.Map.Width>=600&&Named.Contains(id))&&Place(id,at,name))continue;
            Place(id,at,number);
        }
        return labels;

        bool Place(MarsSite id,Vector2 at,string text)
        {
            const int size=11,height=13;
            var w=width(text,size)+4;
            for(int radius=13;radius<=61;radius+=6)
                for(int step=0;step<16;step++)
                {
                    // Up first, then alternately right and left of it.
                    var turn=(step+1)/2*(step%2==1?1:-1)*MathF.Tau/16;
                    var centre=at+new Vector2(MathF.Sin(turn)*(radius+w*.5f-7),-MathF.Cos(turn)*radius);
                    var box=new HudRect((int)MathF.Floor(centre.X-w*.5f),(int)MathF.Floor(centre.Y-height*.5f),w,height);
                    if(box.X<chart.Map.X+3||box.Y<chart.Map.Y+3||box.X+box.Width>chart.Map.X+chart.Map.Width-3||box.Y+box.Height>chart.Map.Y+chart.Map.Height-3)continue;
                    if(used.Any(u=>Overlap(u,box))||points.Any(p=>Near(box,p.At,7)))continue;
                    used.Add(box);labels.Add(new(id,text,at,box,size));
                    return true;
                }
            return false;
        }
        static bool Overlap(HudRect a,HudRect b)=>a.X<b.X+b.Width&&b.X<a.X+a.Width&&a.Y<b.Y+b.Height&&b.Y<a.Y+a.Height;
        static bool Near(HudRect r,Vector2 p,float margin)=>p.X>r.X-margin&&p.X<r.X+r.Width+margin&&p.Y>r.Y-margin&&p.Y<r.Y+r.Height+margin;
    }

    public static string[] Details(JezeroPlace p,bool french)
    {
        var kind=(p.Kind,french) switch
        {
            (JezeroPlaceKind.RoverStop,true)=>"NASA / arrêt du rover",
            (JezeroPlaceKind.RoverStop,false)=>"NASA / rover stop",
            (JezeroPlaceKind.Anchor,true)=>"NASA / ancre de reconstruction",
            (JezeroPlaceKind.Anchor,false)=>"NASA / reconstruction anchor",
            (JezeroPlaceKind.ReliefReading,true)=>$"USGS / lu sur le relief, ±{p.UncertaintyMetres} m",
            (JezeroPlaceKind.ReliefReading,false)=>$"USGS / read on the relief, ±{p.UncertaintyMetres} m",
            (JezeroPlaceKind.Inferred,true)=>$"Déduit d’un arrêt du rover, ±{p.UncertaintyMetres} m",
            (JezeroPlaceKind.Inferred,false)=>$"Inferred from a rover stop, ±{p.UncertaintyMetres} m",
            (_,true)=>$"Secteur approximatif, ±{p.UncertaintyMetres} m",
            _=>$"Approximate sector, ±{p.UncertaintyMetres} m",
        };
        var digits=p.Kind==JezeroPlaceKind.ApproximateSector?"F3":"F5";
        var c=System.Globalization.CultureInfo.InvariantCulture;
        return
        [
            $"{Number(p.Id)}. {p.Name(french)}",
            p.See(french),
            $"{p.Place.Latitude.ToString(digits,c)}°N  {p.Place.Longitude.ToString(digits,c)}°E   Sol {p.Sol}  {p.Station}",
            kind+"  "+CheckedDate,
            p.Kind==JezeroPlaceKind.ApproximateSector
                ?(french?"Aucun objet placé ici. Non navigable.":"No object placed here. Not navigable.")
                :(french?"Repère seulement. Non navigable.":"Marker only. Not navigable."),
        ];
    }
}
