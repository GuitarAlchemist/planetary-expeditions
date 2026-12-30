using System.Globalization;

namespace PlanetaryExpeditions;

/// <summary>What happened at a place of <see cref="JezeroPlaces"/>, copied from the same read-only catalogue. French is the catalogue's own wording.</summary>
internal sealed record JezeroPlaceStory(string DateFr,string DateEn,string WhyFr,string WhyEn,string FactFr,string FactEn,
    bool Interpretation,string MoreFr,string MoreEn,int LandingMetres,int AboveLandingMetres)
{
    /// <summary>The date first, then up to four lines. Heights are rounded to 10 m: the two reliefs differ by up to 9 m.</summary>
    public string[] Lines(bool french)
    {
        var more=french?MoreFr:MoreEn;
        if(Interpretation)more=(french?"Interprétation : ":"Interpretation: ")+more;
        string[] lines=[french?DateFr:DateEn,french?WhyFr:WhyEn,french?FactFr:FactEn,more,Where(french)];
        return [..lines.Where(line=>line.Length>0)];
    }

    private string Where(bool french)
    {
        if(LandingMetres==0)return "";
        var c=CultureInfo.GetCultureInfo("");
        var far=LandingMetres<1000?$"{LandingMetres} m":(LandingMetres/1000.0).ToString("F1",c).Replace(".",french?",":".")+" km";
        var up=Math.Abs(AboveLandingMetres);
        var height=up<10?(french?"à la même hauteur":"at the same height"):AboveLandingMetres>0?(french?$"environ {up} m plus haut":$"about {up} m higher"):(french?$"environ {up} m plus bas":$"about {up} m lower");
        return french?$"À {far} de l’atterrissage, {height}":$"{far} from the landing, {height}";
    }
}

internal static class JezeroPlaceStories
{
    /// <summary>The stories need a column of their own: a narrow card keeps the five lines of the place alone.</summary>
    internal const int Column=340,NarrowestCard=860;

    public static readonly IReadOnlyDictionary<MarsSite,JezeroPlaceStory> All=new Dictionary<MarsSite,JezeroPlaceStory>
    {
        [MarsSite.Jezero]=new("Atterrissage le 18 février 2021, position relevée au sol 13","Landed February 18, 2021; position read on sol 13",
            "C’est là que toute la route commence","This is where the whole traverse begins",
            "","",false,"","",0,0),
        [MarsSite.WrightBrothersField]=new("19 avril 2021","April 19, 2021",
            "Premier vol motorisé et contrôlé sur une autre planète","First powered, controlled flight on another planet",
            "Vol de 39,1 s, à 3 m de haut","Flight of 39.1 s, 3 m high",false,"La NASA ne donne pas de coordonnées du terrain","NASA gives no coordinates for the field",20,0),
        [MarsSite.VanZylOverlook]=new("Avril 2021","April 2021",
            "Un bon endroit pour comparer la scène à une vraie photo complète","A good place to compare the scene with a full real photo",
            "Panorama de 992 images, 2,4 milliards de pixels","Panorama of 992 images, 2.4 billion pixels",false,"","",70,0),
        [MarsSite.Rochette]=new("Autoportrait du 10 septembre 2021","Selfie of September 10, 2021",
            "Deux trous de forage visibles, Montdenier et Montagnac","Two visible drill holes, Montdenier and Montagnac",
            "Deux carottes prises dans le même rocher","Two cores taken from the same rock",false,"","",900,0),
        [MarsSite.SouthSeitah]=new("12 septembre 2021","September 12, 2021",
            "On y voit la crête Faillefeu et la butte Santa Cruz","The Faillefeu ridge and the Santa Cruz butte are in view",
            "Mosaïque de 84 images","Mosaic of 84 images",false,"","",890,0),
        [MarsSite.LandingGear]=new("19 avril 2022, vol 26","April 19, 2022, flight 26",
            "Des objets humains posés dans un vrai paysage","Human objects lying in a real landscape",
            "Parachute de 21,5 m","Parachute 21.5 m wide",false,"Aucune coordonnée officielle trouvée","No official coordinates found",1250,10),
        [MarsSite.Kodiak]=new("Avril 2021, vue de loin","April 2021, seen from afar",
            "La silhouette la plus reconnaissable de Jezero","The most recognizable outline in Jezero",
            "Environ 250 m de large selon la NASA","About 250 m wide according to NASA",true,"Ses couches inclinées sont typiques d’un delta dans un lac","Its tilted layers are typical of a delta in a lake",2410,90),
        [MarsSite.EnchantedLake]=new("Printemps 2022","Spring 2022",
            "Premier contact du rover avec les roches du delta","The rover's first contact with the rocks of the delta",
            "","",false,"","",2800,40),
        [MarsSite.WildcatSkinner]=new("Mosaïque du 4 août 2022","Mosaic of August 4, 2022",
            "Quatre carottes en tout, dans les roches du delta","Four cores in all, from the rocks of the delta",
            "Deux carottes par rocher, à environ 20 m l’un de l’autre","Two cores per rock, about 20 m from each other",true,"Wildcat Ridge : boue et sable déposés dans un lac salé qui s’évaporait","Wildcat Ridge: mud and sand laid down in a salty lake that was evaporating",2660,50),
        [MarsSite.ThreeForks]=new("21 décembre 2022 au 28 janvier 2023","December 21, 2022 to January 28, 2023",
            "Le premier dépôt d’échantillons fait sur une autre planète","The first sample depot made on another planet",
            "Dix tubes de 18,6 cm, espacés de 5 à 15 m","Ten tubes of 18.6 cm, 5 to 15 m apart",false,"","",2440,20),
        [MarsSite.Belva]=new("22 avril 2023","April 22, 2023",
            "Une coupe naturelle dans le delta","A natural cut through the delta",
            "Fond à -2494 m, bord entre -2452 et -2396 m, lu ici sur le relief à 1 m","Floor at -2494 m, rim between -2452 and -2396 m, read here on the 1 m relief",true,"Les couches inclinées seraient un ancien banc de sable de rivière","The tilted layers may be an ancient river sand bar",4640,80),
        [MarsSite.TurquoiseBay]=new("5 au 16 octobre 2023","October 5 to 16, 2023",
            "Un secteur où l’on voit des carbonates depuis l’orbite","An area where carbonates are seen from orbit",
            "Une carotte prélevée","One core taken",true,"Les carbonates peuvent garder la trace d’un climat ancien","Carbonates can keep the trace of an ancient climate",6400,160),
        [MarsSite.ValinorHills]=new("18 janvier 2024, vol 72","January 18, 2024, flight 72",
            "La fin des 72 vols","The end of the 72 flights",
            "Vu par le rover à environ 450 m (sol 1052) puis 415 m (sol 1068)","Seen by the rover from about 450 m (sol 1052), then 415 m (sol 1068)",false,"Aucune coordonnée officielle trouvée","No official coordinates found",7860,170),
        [MarsSite.NeretvaDunes]=new("17 mai 2024","May 17, 2024",
            "On se tient dans la rivière qui a nourri le delta","You stand in the river that fed the delta",
            "Environ 400 m de large","About 400 m wide",true,"Vallée creusée par l’eau il y a des milliards d’années","Valley carved by water billions of years ago",8190,220),
        [MarsSite.MountWashburn]=new("27 mai 2024","May 27, 2024",
            "Atoko Point ne ressemble à aucun de ses voisins","Atoko Point looks like none of its neighbours",
            "Pyroxène et feldspath mesurés dans Atoko Point","Pyroxene and feldspar measured in Atoko Point",false,"","",8230,200),
        [MarsSite.BrightAngel]=new("10 juin 2024","June 10, 2024",
            "L’équipe les a surnommées « popcorn »","The team nicknamed them popcorn",
            "","",true,"Billes et crêtes minérales, peut-être liées à de l’eau dans la roche","Spheres and mineral ridges, perhaps linked to water in the rock",8790,210),
        [MarsSite.CheyavaFalls]=new("Juillet 2024","July 2024",
            "Une biosignature possible, gardée dans une carotte","A possible biosignature, kept in a core",
            "Vivianite et greigite identifiées dans les taches","Vivianite and greigite identified in the spots",true,"Biosignature possible selon la NASA. Ce n’est pas une preuve de vie","Possible biosignature according to NASA. This is not proof of life",8770,220),
        [MarsSite.FreyaCastle]=new("13 septembre 2024","September 13, 2024",
            "Il vient sans doute de plus haut","It probably comes from higher up",
            "Environ 20 cm","About 20 cm",true,"Roche magmatique ou transformée, détachée d’une couche plus haute","Igneous or altered rock, detached from a higher layer",8770,320),
        [MarsSite.FarawayRock]=new("27 septembre 2024","September 27, 2024",
            "Une vue d’ensemble du cratère prise à mi-pente","An overview of the crater from halfway up",
            "Mosaïque de 44 images","Mosaic of 44 images",false,"","",8710,410),
        [MarsSite.LookoutHill]=new("10 décembre 2024","December 10, 2024",
            "Environ 780 m plus haut que l’atterrissage","About 780 m higher than the landing",
            "Montée de trois mois et demi","A climb of three and a half months",false,"","",10280,780),
        [MarsSite.WitchHazelHill]=new("10 mai 2025","May 10, 2025",
            "Un secteur de roches très anciennes","An area of very old rocks",
            "Pente de 135 m","Slope of 135 m",true,"Roches d’au moins 3,9 milliards d’années pour la carotte Silver Mountain","Rocks at least 3.9 billion years old for the Silver Mountain core",10900,640),
        [MarsSite.Falbreen]=new("26 mai 2025","May 26, 2025",
            "On distingue des collines à 65 km","Hills are visible 65 km away",
            "Bloc à 4,4 m du rover","Block 4.4 m from the rover",false,"","",11140,610),
        [MarsSite.Phippsaksla]=new("19 septembre 2025","September 19, 2025",
            "Peut-être une météorite","Perhaps a meteorite",
            "Riche en fer et en nickel","Rich in iron and nickel",true,"Météorite possible, pas encore confirmée par la NASA","Possible meteorite, not yet confirmed by NASA",10480,690),
        [MarsSite.Honeyguide]=new("5 décembre 2025","December 5, 2025",
            "Parmi les plus grandes vues par le rover","Among the largest seen by the rover",
            "Plus de 50 observations avec cinq instruments","More than 50 observations with five instruments",true,"Rides inactives, formées par des vents surtout nord-sud","Inactive ripples, shaped by mostly north-south winds",11810,600),
        [MarsSite.CrocodileBridge]=new("18 décembre 2025","December 18, 2025",
            "La plaine change ici : on quitte le rebord","The plain changes here: the rover leaves the rim",
            "Panorama de 980 images, dont neuf du sol 1754","Panorama of 980 images, nine of them from sol 1754",false,"","",12170,600),
        [MarsSite.IdubiPanorama]=new("5 février 2026","February 5, 2026",
            "Première vue de la région d’Idubi","First view of the Idubi region",
            "Mosaïque de 88 images, couleurs renforcées","Mosaic of 88 images, enhanced colours",false,"","",12470,610),
        [MarsSite.Arathusa]=new("11 mars 2026","March 11, 2026",
            "Une roche sans doute plus vieille que le cratère","A rock probably older than the crater",
            "Autoportrait de 61 images","Selfie of 61 images",true,"Roche magmatique, probablement antérieure à Jezero","Igneous rock, probably older than Jezero",12650,610),
        [MarsSite.Arbot]=new("5 avril 2026","April 5, 2026",
            "Le point le plus à l’ouest de cette liste","The westernmost place in this list",
            "Mosaïque de 46 images","Mosaic of 46 images",false,"La NASA écrit « sol 1 882 » pour le 5 avril 2026, mais ce sol tombe en juin","NASA writes sol 1,882 for April 5, 2026, but that sol falls in June",13100,590),
        [MarsSite.IdubiSilica]=new("29 octobre 2026","October 29, 2026",
            "Le lieu le plus récent de la liste","The most recent place in the list",
            "Silice hydratée mesurée","Hydrated silica measured",true,"Restes d’un ancien système d’eau","Remains of an ancient water system",12250,630),
    };
}
