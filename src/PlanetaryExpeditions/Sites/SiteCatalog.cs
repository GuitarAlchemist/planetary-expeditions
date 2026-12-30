using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>A place on the menu.</summary>
/// <param name="Folder">Under the folder of the places. The place is offered only when it is there.</param>
/// <param name="Limit">What was decided about it, shown on the menu: English, French.</param>
/// <param name="Reader">See <see cref="Load"/>.</param>
internal sealed record SiteEntry(string Id, string Folder, (string En, string Fr) Name, SiteAccess Access, (string En, string Fr) Limit, Func<string, CancellationToken, SiteScene> Reader)
{
    /// <summary>
    /// Reads and checks everything, away from the frames. It throws when anything is not as known, and, told to stop,
    /// between two files and every 4 MB within one.
    /// </summary>
    public SiteScene Load(string folder, CancellationToken stop = default) => Reader(folder, stop);
}

/// <summary>
/// The one list of places. TO ADD A PLACE: one entry in <see cref="All"/>, and a function that returns its
/// <see cref="SiteScene"/>. The menu, the keys, the renderer, the way back to Jezero and the checks need no change.
/// </summary>
internal static class SiteCatalog
{
    public static IReadOnlyList<SiteEntry> All { get; } =
    [
        new("jezero-delta", "jezero-delta", ("Jezero, front of the delta", "Jezero, front du delta"), SiteAccess.CameraOnly,
            ("camera only: walking not decided", "caméra seule : marche non décidée"), Delta),
        new("valles-candor", "valles-candor", ("Valles Marineris, Candor", "Valles Marineris, Candor"), SiteAccess.LookOnly,
            ("look around only: walking on hold", "regarder seulement : marche en attente"), Candor),
        new("olympus-pangboche", "olympus-pangboche", ("Olympus Mons, Pangboche", "Olympus Mons, Pangboche"), SiteAccess.CameraOnly,
            ("camera only", "caméra seule"), Pangboche),
        new("hellas-rubans", "hellas-rubans", ("Hellas, banded terrain", "Hellas, terrain rubané"), SiteAccess.CameraOnly,
            ("camera only", "caméra seule"), Hellas),
        new("argyre-galle", "argyre-galle", ("Argyre, Galle crater", "Argyre, cratère Galle"), SiteAccess.CameraOnly,
            ("camera only", "caméra seule"), Argyre),
        new("opportunity-eagle", "opportunity-eagle", ("Meridiani, Eagle crater", "Meridiani, cratère Eagle"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Eagle),
        new("phoenix", "phoenix", ("Arctic plain, Phoenix", "Plaine arctique, Phoenix"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Phoenix),
        new("viking1", "viking1", ("Chryse Planitia, Viking 1", "Chryse Planitia, Viking 1"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Viking1),
        new("viking2", "viking2", ("Utopia Planitia, Viking 2", "Utopia Planitia, Viking 2"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Viking2),
        new("pathfinder", "pathfinder", ("Ares Vallis, Pathfinder", "Ares Vallis, Pathfinder"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Pathfinder),
        new("spirit", "spirit", ("Gusev crater, Spirit", "Cratère Gusev, Spirit"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Spirit),
        new("gale-namib", "gale-namib", ("Gale crater, Namib dune", "Cratère Gale, dune Namib"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Gale),
        new("insight", "insight", ("Elysium Planitia, InSight", "Elysium Planitia, InSight"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Insight),
        new("victoria", "victoria", ("Meridiani, Victoria crater", "Meridiani, cratère Victoria"), SiteAccess.CameraOnly,
            ("camera only: not for walking yet", "caméra seule : marche pas encore ouverte ici"), Victoria),
        new("jezero-sol-709", "jezero-sol-709", ("Jezero delta, measured ground, sol 709", "Delta de Jezero, vrai sol du jour 709"), SiteAccess.CameraOnly,
            ("camera only: a trial", "caméra seule : essai"), MeasuredStop),
    ];

    private const string InsightSamples = "228ed1903ce020ea28860b086b748f4e9d88f934297823ce9f65f7899fafa173";
    private const string VictoriaSamples = "ab425d390e0197f46827212f964cf9ccd8fde44c98b355393c1ca75d443df5cf";
    // The bricks were made for these very samples.
    private const string DeltaSamples = "ff5ea8e8e4795660139d675b68d83344b3febfd7daccf81a893ed1ace75c8e6f";
    private const string EagleSamples = "bd421893b5d8c6435d44d10eaff4ceef7ed35759ce59a8a5b1c956ad1fa0ac93";
    private const string PhoenixSamples = "8bbd805cf6292a27b654670050df246bf18763b96ea7bacd88eef442421b654f";
    private const string Viking1Samples = "c9357bf06af921060086199139060ac4003d22d10308f760f241dbec0902ee0e";
    private const string Viking2Samples = "bf18eaa9a98a7be3e3263a7e835a61c1d2e4b190bcef3f7611e5b1c6f28415cb";
    private const string PathfinderSamples = "2a9231e39ef9a4e2a1f0e251e929dfacd743d932ae8c1f7b0bc3355bd1a637ed";
    private const string SpiritSamples = "8b19b46b8e1358d34bab7ec9d9c725912608b1dd802c0621a9f8bac06013d6b9";
    private const string GaleSamples = "6ee07944cdec6eb3e590241c0e8c9d84601fc225fa7c903feb2ff194b839b962";
    private const string HellasSamples = "76838e5dc5c6706a014b7af4e547a499469d0723dc9dc0b3f6ffb4e232aa712c";
    private const string ArgyreSamples = "fc273b07aaf9653f134ff5ef9fefeeb671f410caf1dbc1b21e48ca8b702843c7";

    /// <summary>
    /// The sealed place, its camera and its relief as they were. With its bricks beside them, the ground also carries what two orbital
    /// photos show: its tone, its hue, and the real boulders, one by one. Without them, the bare ground as before.
    /// Bricks laid on the quiet ground come with it: the noise of the survey is then smoothed for the eye.
    /// </summary>
    private static SiteScene Pangboche(string folder, CancellationToken stop)
    {
        const string id = "olympus-pangboche";
        var place = CameraPlace.LoadForTheMenu(Path.Combine(folder, "olympus-pangboche-camera.json"), stop);
        var bricks = Path.Combine(folder, "briques");
        if (!Directory.Exists(bricks) && !File.Exists(bricks))
        {
            return FromPlace(place, id, new(250, 30), ("ILLUSTRATIVE: colors, sky, sun", "ILLUSTRATIF : couleurs, ciel, Soleil"),
                ("REAL RELIEF: HiRISE, 1 m then 20 m; MOLA far away, a step where they meet", "RELIEF RÉEL : HiRISE à 1 m, puis 20 m ; MOLA au loin, décrochement au raccord"), new("briques", Bare: true));
        }

        Same(place.Place.Id, id);
        using var held = SitePins.Open(bricks, "olympus-pangboche/briques", stop);
        var site = SiteBricks.Load(held, place.Place.Square.Sha256);
        var (quiet, near) = (LaidOnQuietGround(held), Mesh(place.BuildSquare()));
        if (quiet != Directory.Exists(Path.Combine(folder, QuietGround.Folder))) throw new InvalidDataException("the bricks of olympus-pangboche were not laid on this drawn ground");
        if (quiet) near = QuietGround.Draw(near, QuietGround.Load(folder, 512, id, stop), 512);
        var camera = new PlaceCamera(place, new StoneTops(site.Stones).Clear);
        var sun = new LightingSettings(250, 30);
        return new()
        {
            Id = id, Near = near, Around = place.BuildAround(), View = new PlaceView(camera), Sun = sun,
            Shadow = (eye, texels) => FollowingShadow(eye, sun, texels, BoulderShadows(camera.AboveRelief, camera.Stage.ShadowRadius)),
            Look = SiteLook.Bricks, ClearAir = true, Bricks = site, BricksFolder = bricks,
            Lines = french =>
            [
                Where(id, french, place.Elevation(camera.Eye.X, -camera.Eye.Z, camera.Eye.Y)), Air(french, camera.AboveRelief, camera.Stopped),
                french ? "LU D'ORBITE : place et taille des blocs, teinte du sol. INVENTÉ : formes, gravier, grain" : "READ FROM ORBIT: where boulders stand, their size, the ground's hue. INVENTED: shapes, gravel, grain",
                quiet
                    ? french ? "RELIEF RÉEL, HiRISE à 1 puis 20 m ; petites bosses adoucies POUR L'OEIL. MOLA au loin" : "REAL RELIEF, HiRISE at 1 then 20 m; small bumps smoothed FOR THE EYE. MOLA far away"
                    : french ? "RELIEF RÉEL : HiRISE à 1 m, puis 20 m ; MOLA au loin, décrochement au raccord" : "REAL RELIEF: HiRISE, 1 m then 20 m; MOLA far away, a step where they meet",
            ],
        };
    }

    private static bool LaidOnQuietGround(PinnedFolder bricks)
    {
        using var site = System.Text.Json.JsonDocument.Parse(bricks.Bytes(SitePins.SiteFile));
        return site.RootElement.TryGetProperty("drawnGround"u8, out _);
    }

    // Metres a low camera keeps over the rocks around it.
    internal const float LowOver = .4f;

    // Boulders of one to seven metres throw their shadows farther than the 60 m that small stones need: sharp near the ground, the whole square from high up.
    private static float BoulderShadows(float above, float whole) => above < 25 ? 110 : above < 60 ? 200 : whole;

    /// <summary>
    /// As at Hellas: the camera and the far relief of the sealed profile, and under it the whole measured tile, which the bricks were made
    /// for, drawn without the noise of its survey. The cliff is drawn from a grid of 2 m. Its shade is the sun of the HiRISE photo, 15:54 there.
    /// </summary>
    private static SiteScene Argyre(string folder, CancellationToken stop)
    {
        const string id = "argyre-galle";
        var sun = new LightingSettings(300, 21);
        var place = CameraPlace.LoadForTheMenu(Path.Combine(folder, "argyre-galle-2m-camera.json"), stop);
        Same(place.Place.Id, CameraPlaceProfile.ArgyreFine.Id);
        using var held = SitePins.Open(folder, id, stop);
        var tile = Tile(held, id, ArgyreSamples);
        SameSquare(held.Bytes(place.Place.Square.Name), 512, held.Bytes(id + ".f32"), 641, 64, ArgyreSamples);
        var bricks = Path.Combine(folder, "briques");
        using var laid = SitePins.Open(bricks, id + "/briques", stop);
        var camera = new PlaceCamera(place);
        return new()
        {
            Id = id, Near = QuietGround.Draw(tile.RegionalNativeGroundMesh(), QuietGround.Load(folder, 641, stop: stop), 641), Around = place.BuildAround(), View = new PlaceView(camera), Sun = sun,
            Shadow = (eye, texels) => FollowingShadow(eye, sun, texels),
            Look = SiteLook.Bricks, Bricks = SiteBricks.Load(laid, ArgyreSamples), BricksFolder = bricks,
            Lines = french =>
            [
                Where(id, french, place.Elevation(camera.Eye.X, -camera.Eye.Z, camera.Eye.Y)), Air(french, camera.AboveRelief, camera.Stopped),
                french ? "LU D'ORBITE : fissures, clair et sombre du sol. SUPPOSÉ : teinte, creux, croûte, pierres" : "READ FROM ORBIT: cracks, light and dark of the ground. ASSUMED: hue, depth, crust, stones",
                french ? "RELIEF RÉEL, HiRISE à 1, 2 puis 20 m ; bosses de moins de 4 m adoucies POUR L'OEIL. MOLA au loin" : "REAL RELIEF, HiRISE at 1, 2 then 20 m; bumps under 4 m smoothed FOR THE EYE. MOLA far away",
            ],
        };
    }

    private static SiteScene FromPlace(CameraPlace place, string id, LightingSettings sun, (string En, string Fr) look, (string En, string Fr) relief, MissingDress? missing)
    {
        Same(place.Place.Id, id);
        var camera = new PlaceCamera(place);
        var (near, around) = (Mesh(place.BuildSquare()), place.BuildAround());
        return new()
        {
            Id = id, Near = near, Around = around, View = new PlaceView(camera), Sun = sun, Missing = missing,
            Shadow = (_, _) => (camera.Stage.ShadowCenter, camera.Stage.ShadowRadius),
            Lines = french => [Where(id, french, place.Elevation(camera.Eye.X, -camera.Eye.Z, camera.Eye.Y)), Air(french, camera.AboveRelief, camera.Stopped), french ? look.Fr : look.En, french ? relief.Fr : relief.En],
        };
    }

    /// <summary>
    /// The camera and the far relief of the sealed profile; under it the whole measured tile, which the bricks were made for. Bricks laid on
    /// the drawn ground come with it: ribs and ledges stand out as the photo lights them, and throw their shadows farther than small stones.
    /// </summary>
    private static SiteScene Hellas(string folder, CancellationToken stop)
    {
        const string id = "hellas-rubans";
        var place = CameraPlace.LoadForTheMenu(Path.Combine(folder, "hellas-rubans-2m-camera.json"), stop);
        Same(place.Place.Id, CameraPlaceProfile.HellasFine.Id);
        using var held = SitePins.Open(folder, id, stop);
        var tile = Tile(held, id, HellasSamples);
        SameSquare(held.Bytes(place.Place.Square.Name), 512, held.Bytes(id + ".f32"), 641, 64, HellasSamples);
        var bricks = Path.Combine(folder, "briques");
        using var laid = SitePins.Open(bricks, id + "/briques", stop);
        stop.ThrowIfCancellationRequested();
        var camera = new PlaceCamera(place);
        var seam = FarSeam.Load(folder, place.Place, stop);
        var (quiet, near) = (LaidOnQuietGround(laid), tile.RegionalNativeGroundMesh());
        var sun = quiet ? new LightingSettings(320, 20) : new LightingSettings(317, 25); // on the drawn ground, the sun of the HiRISE photo: 319.6 and 20 degrees
        if (quiet != Directory.Exists(Path.Combine(folder, QuietGround.Folder))) throw new InvalidDataException("the bricks of hellas-rubans were not laid on this drawn ground");
        if (quiet) near = QuietGround.Draw(near, QuietGround.Load(folder, 641, id, stop), 641);
        return new()
        {
            Id = id, Near = near, Around = seam is null ? place.BuildAround() : place.BuildAround(seam), View = new PlaceView(camera), Sun = sun,
            Shadow = (eye, texels) => quiet ? FollowingShadow(eye, sun, texels, BoulderShadows(camera.AboveRelief, camera.Stage.ShadowRadius)) : FollowingShadow(eye, sun, texels),
            Look = SiteLook.Bricks, Bricks = SiteBricks.Load(laid, HellasSamples), BricksFolder = bricks,
            Missing = seam is null ? new(FarSeam.Folder, Bare: false) : null,
            Lines = french =>
            [
                Where(id, french, place.Elevation(camera.Eye.X, -camera.Eye.Z, camera.Eye.Y)), Air(french, camera.AboveRelief, camera.Stopped),
                quiet
                    ? french ? "RÉEL : relief. POUR L'OEIL : petites bosses. SUPPOSÉ : teinte, pierres, croûte" : "REAL: relief. FOR THE EYE: small bumps. ASSUMED: hue, stones, crust"
                    : french ? "SUPPOSÉ : teinte, pierres, croûte, grain. RÉEL : relief, dessin du sol, contraste accentué" : "ASSUMED: hue, stones, crust, grain. REAL: relief, drawing of the ground, contrast raised",
                (french, seam is null) switch
                {
                    (true, true) => "HiRISE à 1, 2 puis 20 m ; MOLA au loin, fausse marche d'environ 43 m à l'ouest",
                    (false, true) => "HiRISE at 1, 2 then 20 m; MOLA far away, a false step of about 43 m to the west",
                    (true, false) => "HiRISE à 1, 2 puis 20 m ; MOLA au loin, raccordée POUR L'OEIL sur 10 km",
                    (false, false) => "HiRISE at 1, 2 then 20 m; MOLA far away, joined FOR THE EYE over 10 km",
                },
            ],
        };
    }

    private static SiteScene Delta(string folder, CancellationToken stop)
    {
        const string id = "jezero-delta";
        var sun = new LightingSettings(166.8, 47.2);
        using var held = SitePins.Open(folder, id, stop);
        var tile = Tile(held, "relief", DeltaSamples);
        var mesh = tile.RegionalNativeGroundMesh();
        var (low, high) = (new Vector2(mesh.Min(v => v.Position.X), -mesh.Max(v => v.Position.Z)), new Vector2(mesh.Max(v => v.Position.X), -mesh.Min(v => v.Position.Z)));
        var up = tile.DrawnHeight(0, 0) ?? throw new InvalidDataException("no relief at the start");
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(355));
        var view = new TileView(tile.DrawnHeight, low, high, Geometry.World(0, 0, up + 2), Geometry.World(sin, cos, 0), ceiling: 80, fieldOfView: float.DegreesToRadians(43));
        return new()
        {
            Id = id, Near = mesh, View = view, Sun = sun, Shadow = (eye, texels) => FollowingShadow(eye, sun, texels),
            Look = SiteLook.Bricks, Bricks = SiteBricks.Load(held, DeltaSamples), BricksFolder = folder,
            Lines = french =>
            [
                Where(id, french, -2522.1693676731734 + view.Eye.Y), Air(french, view.AboveRelief, view.Stopped),
                french ? "RÉEL : relief HiRISE à 1 m, clarté et dalles vues d'orbite" : "REAL: HiRISE relief, 1 m; brightness and slabs seen from orbit",
                french ? "INVENTÉ : pierres et grain. Le relief s'arrête à 300 m" : "INVENTED: stones and grain. The relief ends 300 m away",
            ],
        };
    }

    /// <summary>
    /// The delta's own tile, from where Perseverance stood on sol 709, under the sun of that photo. 203 m2 of the ground around it were measured
    /// in the rover's stereo photos; the rest of the square is filled, and says so.
    /// </summary>
    private static SiteScene MeasuredStop(string folder, CancellationToken stop)
    {
        const string id = "jezero-sol-709";
        using var whole = SitePins.Open(folder, id, stop);
        // The detail is a folder of its own: a few files read in place of the same names, the rest from the place as it is.
        var sharp = MeasuredGround.Detailed ? Path.Combine(folder, MeasuredGround.DetailFolder) : null;
        using var over = sharp is null ? null : SitePins.Open(sharp, $"{id}/{MeasuredGround.DetailFolder}", stop, whole);
        var held = over ?? whole;
        var tile = Tile(held, "relief", DeltaSamples);
        var ground = MeasuredGround.Load(held, tile, DeltaSamples);
        var mesh = tile.RegionalNativeGroundMesh();
        var (low, high) = (new Vector2(mesh.Min(v => v.Position.X), -mesh.Max(v => v.Position.Z)), new Vector2(mesh.Max(v => v.Position.X), -mesh.Min(v => v.Position.Z)));
        var view = new TileView(ground.Height, low, high, ground.Photo.Eye, ground.Photo.Axis, ceiling: 80, fieldOfView: float.DegreesToRadians(55));
        var middle = Geometry.World(ground.Rover.X, ground.Rover.Y, ground.Height(ground.Rover.X, ground.Rover.Y) ?? throw new InvalidDataException("no ground at the stop"));
        return new()
        {
            Id = id, Near = ground.Cut(mesh), Measured = ground, View = view, Sun = ground.Sun,
            // Close to the square the shadow map covers little more than it, so that an edge of a few centimetres throws its shadow.
            Shadow = (eye, texels) => FollowingShadow(eye, ground.Sun, texels, Vector3.Distance(eye, middle) < 20 && view.AboveRelief < 6 ? 20 : 60),
            Look = SiteLook.Bricks, Bricks = SiteBricks.Load(held, DeltaSamples, ground.Exposure), BricksFolder = sharp ?? folder,
            Lines = french =>
            [
                Where(id, french, -2522.1693676731734 + view.Eye.Y), Air(french, view.AboveRelief, view.Stopped),
                french ? "MESURÉ : 203 m² de sol, photos de Perseverance. RÉEL : HiRISE à 1 m, fini à 130 m à l'ouest" : "MEASURED: 203 m2 of ground, Perseverance's photos. REAL: HiRISE, 1 m, ends 130 m to the west",
                (french, sharp) switch
                {
                    (true, null) => "INVENTÉ : le reste du carré, pierres debout et grain",
                    (false, null) => "INVENTED: the rest of the square, standing stones, grain",
                    (true, _) => "VU EN PHOTO : bords et gravier. INVENTÉ : le reste, pierres debout, grain",
                    _ => "SEEN IN A PHOTO: edges, gravel. INVENTED: the rest, standing stones, grain",
                },
            ],
        };
    }

    /// <summary>From where Opportunity's lander stood, towards the bright outcrop. The tile holds the very samples of the one prepared for walking to Endurance.</summary>
    private static SiteScene Eagle(string folder, CancellationToken stop) => Landing(folder, stop, "opportunity-eagle", EagleSamples, -1386.36, (
        "760eead8e9b83212c02706526bcd8e400abb460b9e0487f7327734eb889d3b33", "0148a6563c0968254081910ce6ddf6a9823722c9cca93e6996ad93a10de9a761"), new(250, 30), new(0, 0), 1.7f, 315,
        french => french ? "PUBLIÉ : teintes. LU D'ORBITE : roche claire. INVENTÉ : pierres, grain" : "PUBLISHED: hues. READ FROM ORBIT: bright rock. INVENTED: stones, grain",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, qui adoucit le cratère ; MOLA recalée au nord" : "REAL RELIEF: HiRISE, 1 m, which smooths the crater; MOLA brought to its level to the north");

    /// <summary>
    /// Beside Phoenix's lander, whose own hump is in the relief. The published grid is polar and kept as it is, so that no height
    /// is resampled: here "north" is the grid's, and true north lies at azimuth 126.
    /// </summary>
    private static SiteScene Phoenix(string folder, CancellationToken stop) => Landing(folder, stop, "phoenix", PhoenixSamples, -4131.32, (
        "de37b967e87b82d15d75cba805c987b124765558d17a529ac90e97ed8ae7e9d5", "cf93041e7bddc68d49ed5ea4c25819a204d33a09685f49b630e3e12ea4171d99"), new(35, 20), new(-12, -9), 2f, 125.75f,
        french => french ? "PUBLIÉ : part des pierres. LU D'ORBITE : polygones. SUPPOSÉ : teintes, grain" : "PUBLISHED: share of stones. READ FROM ORBIT: polygons. ASSUMED: hues, grain",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, grille polaire ; la bosse au départ est l'atterrisseur" : "REAL RELIEF: HiRISE, 1 m, polar grid; the hump at the start is the lander itself");

    /// <summary>From where Viking 1 stands. Its rocks were found in one orbital photo at 25 cm; two in three also show a shadow in the second one, at 1 m (one in twenty by chance).</summary>
    private static SiteScene Viking1(string folder, CancellationToken stop) => Landing(folder, stop, "viking1", Viking1Samples, -3646.88, (
        "1565a742dec9b4e8c79befa124bbbee0c6a718777b1e730a25fbbe126e280244", "f6db4624f5ae4cfc2931b01af8f77e4df6ae2e83f2fde2b87c3092595ac564d5"), new(262, 32), new(0, 0), 1.7f, 60,
        french => french ? "LU D'ORBITE : gros blocs, clair et sombre. SUPPOSÉ : teintes. INVENTÉ : le reste" : "READ FROM ORBIT: large rocks, light and dark. ASSUMED: hues. INVENTED: the rest",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis 4 m ; MOLA au loin. Atterrisseur non dessiné" : "REAL RELIEF: HiRISE, 1 m then 4 m; MOLA far away. Lander not drawn", boulders: true);

    /// <summary>From where Viking 2 stands, on a plain strewn with rocks: 14,427 of them placed from orbital photos. Nine in ten of the largest quarter show their shadow in both, half of all of them do.</summary>
    private static SiteScene Viking2(string folder, CancellationToken stop) => Landing(folder, stop, "viking2", Viking2Samples, -4492.20, (
        "de308e9585204f865f95c9be2fbd3569444dd3e00a73e88ec44dccfb35c48b10", "586df9dc6dcebea03411ac94097f50690eee02fe9a232145003d8072cb26404b"), new(246, 30), new(0, 0), 1.7f, 20,
        french => french ? "LU D'ORBITE : gros blocs, clair et sombre. SUPPOSÉ : teintes. INVENTÉ : le reste" : "READ FROM ORBIT: large rocks, light and dark. ASSUMED: hues. INVENTED: the rest",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis 4 m ; MOLA au loin. Atterrisseur non dessiné" : "REAL RELIEF: HiRISE, 1 m then 4 m; MOLA far away. Lander not drawn", boulders: true);

    /// <summary>From where Pathfinder stands, towards the Twin Peaks, about a kilometre away.</summary>
    private static SiteScene Pathfinder(string folder, CancellationToken stop) => Landing(folder, stop, "pathfinder", PathfinderSamples, -3678.23, (
        "11a19bfaaefd670b84f912872acd245c026833ef397fa144fd20a6792b62b72d", "77a3b28aa6ebd108cac3bc048e427a91062c0227c31247926748aad072150610"), new(282, 34), new(0, 0), 1.7f, 245,
        french => french ? "LU D'ORBITE : gros blocs, clair et sombre. PUBLIÉ : teintes. INVENTÉ : le reste" : "READ FROM ORBIT: large rocks, light and dark. PUBLISHED: hues. INVENTED: the rest",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis 4 m ; MOLA au loin. Atterrisseur non dessiné" : "REAL RELIEF: HiRISE, 1 m then 4 m; MOLA far away. Lander not drawn", boulders: true);

    /// <summary>From where Spirit landed, towards the Columbia Hills, two to three kilometres away. Few large rocks here: the nearest seen from orbit stands 114 m away.</summary>
    private static SiteScene Spirit(string folder, CancellationToken stop) => Landing(folder, stop, "spirit", SpiritSamples, -1944.94, (
        "8775423b343c981702aa68f91c3285b88b4aa20e6926aeb82616dc5199dc6ef6", "67e2ed75286d10fcc3ceca7e3c6834c6a844de5b293e9b376524d4058870fb21"), new(298, 34), new(0, 0), 1.7f, 112,
        french => french ? "LU D'ORBITE : gros blocs, clair et sombre. SUPPOSÉ : teintes. INVENTÉ : le reste" : "READ FROM ORBIT: large rocks, light and dark. ASSUMED: hues. INVENTED: the rest",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis 4 m ; MOLA au loin. Atterrisseur non dessiné" : "REAL RELIEF: HiRISE, 1 m then 4 m; MOLA far away. Lander not drawn", boulders: true);

    /// <summary>
    /// Where Curiosity stood on sol 1197, at the point published for its camera (Newman et al. 2017), facing the dune. The skyline is NOT
    /// settled against NASA's panorama: the true placing beats the false ones by too little, so nothing was moved to make it fit.
    /// </summary>
    private static SiteScene Gale(string folder, CancellationToken stop) => Landing(folder, stop, "gale-namib", GaleSamples, -4419.91, ("ef68374025d88e2a536752d22ffe901f2ef919419cd60fbe5efa40a331c5d3f6", "74084534ab6f6a73e0719db45b9abdaffb0160dd399fae5c5072649b38728ca7"), new(303, 31), new(0, 0), 2f, 20,
        french => french ? "LU D'ORBITE : sable, roche, rides. INVENTÉ : dalles, pierres, bleu" : "READ FROM ORBIT: sand, rock, ripples. INVENTED: slabs, stones, blue",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis plus large ; HRSC et MOLA au loin" : "REAL RELIEF: HiRISE, 1 m, then coarser; HRSC and MOLA far away",
        beyond: "d75fd9147b5031676861f8ecd0941fa7fc2cc8283c542b592fc1191a9083bf60");

    /// <summary>
    /// From where InSight stands, in its shallow hollow. The published coordinates belong to a frame 273 m away from this relief's:
    /// the place was found again by fourteen small craters around the lander, and the relief there has the published height within 0.1 m.
    /// </summary>
    private static SiteScene Insight(string folder, CancellationToken stop) => Landing(folder, stop, "insight", InsightSamples, -2613.36, (
        "7f04a2bc29f707a4a45cd2eb155a0ba1d1c69f1cf4f0de374071ec6d214b51d8", "2147e2939b2fc19f0c5bc4a1c142e5a86ac73add5448a08a9215805c4f76d475"), new(280, 34), new(0, 0), 1.7f, 90,
        french => french ? "PUBLIÉ : part des pierres. LU D'ORBITE : clair et sombre. SUPPOSÉ : teintes. INVENTÉ : pierres" : "PUBLISHED: share of stones. READ FROM ORBIT: light and dark. ASSUMED: hues. INVENTED: stones",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, puis 4 m ; MOLA au loin. Atterrisseur non dessiné" : "REAL RELIEF: HiRISE, 1 m then 4 m; MOLA far away. Lander not drawn");

    /// <summary>
    /// On the rim of Victoria, beside Duck Bay, over the whole crater: 750 m across, 75 m deep. The cliffs throw their shadows across the
    /// tile, so all of it is in the shadow map. Under 5.6 m the bumps of this survey show in neither of its two photos (agreement 0.03 to
    /// 0.23 on the slopes, none on the dunes): they are smoothed when drawn, by 2.5 m at most. Hues are those published for Eagle, 6 km away on the same plain.
    /// </summary>
    private static SiteScene Victoria(string folder, CancellationToken stop) => Landing(folder, stop, "victoria", VictoriaSamples, -1376, (
        "a2d1a0ae727c74bf81f11e8448d1b5266ed1eac8e4157c927fd2c4aec83a499f", "80d71dd3bcaaccb5aafef216bcec0454bda977e461b3947ccb4c4c19b3086f40"), new(292, 36), new(-339, 146), 2.2f, 84,
        french => french ? "LU D'ORBITE : 67 blocs, roche claire. SUPPOSÉ : teintes d'Eagle. INVENTÉ : pierres, grain" : "READ FROM ORBIT: 67 rocks, bright rock. ASSUMED: Eagle's hues. INVENTED: stones, grain",
        french => french ? "RELIEF RÉEL : HiRISE à 1 m, bosses du relevé adoucies POUR L'ŒIL ; MOLA au loin" : "REAL RELIEF: HiRISE, 1 m, the survey's bumps smoothed FOR THE EYE; MOLA far away", boulders: true, shadows: 500, smoothed: VictoriaDrawn(folder, stop), pitch: -.17f);


    private static SmoothedRelief VictoriaDrawn(string folder, CancellationToken stop)
    {
        using var held = SitePins.Open(Path.Combine(folder, "adouci"), "victoria/adouci", stop);
        return new(held.Bytes("victoria-adouci.f32"), 960, 900, 2.5f);
    }

    /// <summary>A landing place with bricks: the measured tile, then 4 m and 40 m grids to the horizon, and a camera at a lander's height.</summary>
    /// <param name="boulders">Real rocks stand here, some taller than the eye: the camera goes over them, and their shadows reach farther.</param>
    /// <param name="beyond">The samples of a third, still wider grid, "loin", where a mountain or a rim stands behind the horizon's.</param>
    private static SiteScene Landing(string folder, CancellationToken stop, string id, string samples, double elevation, (string Tour, string Horizon) far, LightingSettings sun, Vector2 start, float eyeHeight, float bearing, Func<bool, string> look, Func<bool, string> relief, bool boulders = false, string? beyond = null, float shadows = 0, SmoothedRelief? smoothed = null, float pitch = -.12f)
    {
        using var held = SitePins.Open(folder, id, stop);
        var tile = Tile(held, id, samples);
        var bricks = Path.Combine(folder, "briques");
        using var laid = SitePins.Open(bricks, id + "/briques", stop);
        var site = SiteBricks.Load(laid, samples);
        var mesh = tile.RegionalNativeGroundMesh();
        var (low, high) = (new Vector2(mesh.Min(v => v.Position.X), -mesh.Max(v => v.Position.Z)), new Vector2(mesh.Max(v => v.Position.X), -mesh.Min(v => v.Position.Z)));
        var ground = smoothed?.Higher(tile.DrawnHeight, mesh) ?? tile.DrawnHeight;
        var up = ground(start.X, start.Y) ?? throw new InvalidDataException("no relief at the start");
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(bearing));
        var view = new TileView(ground, low, high, Geometry.World(start.X, start.Y, up + eyeHeight), Geometry.World(sin, cos, pitch), ceiling: 30, fieldOfView: float.DegreesToRadians(43), over: boulders ? new StoneTops(site.Stones, LowOver).Clear : null, farthest: beyond is null ? 25_000 : 100_000);
        return new()
        {
            Id = id, Near = smoothed?.Draw(mesh) ?? mesh, Around = [.. Tile(held, "tour", far.Tour).BuildDistantMesh(2), .. Tile(held, "horizon", far.Horizon).BuildDistantMesh(1),
                .. beyond is null ? [] : Tile(held, "loin", beyond).BuildDistantMesh(1)],
            View = view, Sun = sun, Shadow = (eye, texels) => FollowingShadow(eye, sun, texels, shadows > 0 ? shadows : boulders ? 80 : 60),
            Look = SiteLook.Bricks, Bricks = site, BricksFolder = bricks,
            Lines = french => [Where(id, french, elevation + view.Eye.Y), Air(french, view.AboveRelief, view.Stopped), look(french), relief(french)],
        };
    }

    private static SiteScene Candor(string folder, CancellationToken stop)
    {
        const string id = "valles-candor";
        var walk = new PlaceWalk(MeasuredPlace.Load(Path.GetFullPath(folder), MeasuredPlace.Candor, stop));
        var sun = walk.Place.Sun;
        stop.ThrowIfCancellationRequested();
        // The look of the picture study, when its folder lies beside the relief. The walk and its stop never see it.
        var dress = OrbitalDress.Candor(Path.GetFullPath(folder), walk.Measured, stop);
        var foot = walk.Stage.Eye - new Vector3(0, walk.Stage.EyeHeight, 0);
        return new()
        {
            Id = id, Near = dress?.Ground ?? Mesh(walk.Mesh), Around = dress?.Around ?? walk.Around, View = new StandingView(walk), Sun = sun, Dress = dress,
            Shadow = (eye, texels) => dress is null ? (MeasuredPlace.ShadowCenter(eye, sun, texels), MeasuredPlace.ShadowRadius) : (foot, OrbitalDress.WideShadow),
            Look = SiteLook.ThinAir, AnchorElevation = walk.Place.ElevationMeters,
            Missing = dress is null ? new(OrbitalDress.Folder, Bare: true) : dress.Pictures.Count == 0 ? new(FinerCandor.Folder, Bare: false) : null,
            Lines = french =>
            [
                Where(id, french, walk.Measured.Elevation(walk.Camera.Eye.X, -walk.Camera.Eye.Z, walk.Camera.Eye.Y - walk.Stage.EyeHeight)),
                french ? "REGARDER SEULEMENT : la marche est en attente ici" : "LOOK AROUND ONLY: walking is on hold here",
                .. dress is { Pictures.Count: > 0 } ? french
                    ? ["RÉEL : relief à 1 m, clarté d'orbite, 458 blocs. DÉDUIT : sable, couches, ravines", "INVENTÉ : teintes, plaques, petites pierres, forme des blocs, rides. ILLUSTRATIF : ciel"]
                    : ["REAL: relief, 1 m, light from orbit, 458 blocks. DEDUCED: sand, layers, gullies", "INVENTED: hues, plates, small stones, shapes of blocks, ripples. ILLUSTRATIVE: sky"]
                : dress is not null ? french
                    ? ["RÉEL : relief à 1 m, clarté vue d'orbite, place de 458 blocs. DÉDUIT : roche ou sable", "INVENTÉ : teintes, petites pierres, forme des blocs, plaques, rides. ILLUSTRATIF : ciel"]
                    : (string[])["REAL: relief, 1 m, brightness seen from orbit, places of 458 blocks. DEDUCED: rock or sand", "INVENTED: hues, small stones, shapes of blocks, plates, ripples. ILLUSTRATIVE: sky"]
                : [
                french ? $"LUMINOSITÉ RÉELLE : {walk.Place.PictureFr}. ILLUSTRATIF : teinte, ciel" : $"REAL BRIGHTNESS: {walk.Place.Picture}. ILLUSTRATIVE: hue, sky",
                french ? $"RELIEF RÉEL : {walk.Place.ReliefFr}" : $"REAL RELIEF: {walk.Place.Relief}"],
            ],
        };
    }

    private static string Where(string id, bool french, double elevation)
    {
        var name = All.Single(e => e.Id == id).Name;
        return string.Create(CultureInfo.InvariantCulture, $"{(french ? name.Fr : name.En).ToUpperInvariant()}   {elevation:F0} m");
    }

    private static string Air(bool french, float above, bool stopped) => french
        ? FormattableString.Invariant($"CAMÉRA SEULE, {above:F0} m au-dessus du relief : {(stopped ? "limite atteinte" : "on ne marche pas ici")}")
        : FormattableString.Invariant($"CAMERA ONLY, {above:F0} m above the relief: {(stopped ? "limit reached" : "nobody walks here")}");

    // 60 m around the eye, as Jezero's own shadows are, moved by whole texels only so that no shadow's edge crawls.
    private static (Vector3, float) FollowingShadow(Vector3 eye, LightingSettings sun, int texels, float radius = 60)
    {
        var view = Geometry.SunView(sun, Vector3.Zero, radius);
        var texel = 2f / texels;
        var at = Vector3.Transform(eye, view);
        var snapped = new Vector3(MathF.Floor(at.X / texel) * texel, MathF.Floor(at.Y / texel) * texel, MathF.Floor(at.Z * 64) / 64);
        return Matrix4x4.Invert(view, out var back) ? (Vector3.Transform(snapped, back), radius) : throw new InvalidOperationException("the sun has no direction");
    }

    private static TerrainTile Tile(PinnedFolder held, string name, string samples)
    {
        var tile = TerrainTile.Load(held.Bytes(name + ".json"), held.Bytes(name + ".f32"));
        return tile.SamplesSha256 == samples ? tile : throw new InvalidDataException($"{name}.json is not the relief the app knows");
    }

    private static void Same(string is_, string wanted)
    {
        if (is_ != wanted) throw new InvalidDataException($"this folder holds {is_}, not {wanted}");
    }

    /// <summary>The sealed square must be the middle of the tile the bricks were made for, sample by sample.</summary>
    internal static void SameSquare(byte[] square, int side, byte[] tile, int width, int offset, string samples)
    {
        var inner = MemoryMarshal.Cast<byte, float>(square.AsSpan());
        var outer = MemoryMarshal.Cast<byte, float>(tile.AsSpan());
        if (inner.Length != side * side || outer.Length != width * width || Convert.ToHexStringLower(SHA256.HashData(tile)) != samples) throw new InvalidDataException("the tile under the bricks has another size");
        for (var row = 0; row < side; row++)
        {
            if (!inner.Slice(row * side, side).SequenceEqual((ReadOnlySpan<float>)outer.Slice(((row + offset) * width) + offset, side))) throw new InvalidDataException("the sealed square is not the middle of the tile under the bricks");
        }
    }

    // Built for this visit alone: nobody else holds it, so it needs no copy.
    private static Vertex[] Mesh(StageMesh built) => ImmutableCollectionsMarshal.AsArray(built.Vertices)!;
}
