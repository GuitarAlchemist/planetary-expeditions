using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>Opt-in source variants. The production shader contract is shared, not re-declared.</summary>
internal static class PilotShaderSources
{
    public static string PathOf(string root,string filename)=>Path.Combine(root,"pilot",filename);
    public static byte[] FlightVertex(string root,string filename,bool lean) => ShaderSources.Compile(PathOf(root,filename),ShaderKind.VertexShader,
        lean ? source=>source.Replace("#include \"flight-pose.glsl\"","#include \"flight-pose-lean.glsl\"") : null);

    public static byte[] MoonSurfaceFragment(string root) => SlangTerrain.Enabled ? SlangTerrain.Read(root,"moonFragment") : ShaderSources.Compile(Path.Combine(root,"terrain.frag"),ShaderKind.FragmentShader,source =>
    {
        const string main="void main()", normal="vec3 n = normalize(inNormal);", color="outColor = vec4(inColor * (";
        if(!source.Contains(main,StringComparison.Ordinal)||!source.Contains(normal,StringComparison.Ordinal)||!source.Contains(color,StringComparison.Ordinal))
            throw new InvalidDataException("Moon surface shader cannot find the original airless shading contract.");
        return source.Replace(main,"#include \"moon-ground-detail.glsl\"\nvoid main()",StringComparison.Ordinal)
            .Replace(normal,"vec3 n = normalize(inNormal); vec3 material=inColor; moonLocalDetail(inPos,n,material);",StringComparison.Ordinal)
            .Replace(color,"outColor = vec4(material * (",StringComparison.Ordinal);
    });

    /// <summary>One of the shared vertex stages, for a rover wheel that turns on its axle. Where the wheels are comes from the mesh on screen.</summary>
    public static byte[] RolledWheelVertex(string root,string file,System.Numerics.Vector3[] middles,System.Numerics.Vector3 axle)=>
        ShaderSources.Compile(Path.Combine(root,file),ShaderKind.VertexShader,source=>
        {
            const string main="void main()";
            if(source.Split(main).Length!=2)throw new InvalidDataException($"{file} has no single {main}.");
            var names=file.EndsWith("ingenuity.vert",StringComparison.Ordinal)?("position","normal"):("inPos","inNormal");
            return source.Replace(main,FormattableString.Invariant($"const vec3 AXLE = {Vec(axle)};\nconst vec3 MIDDLES[{middles.Length}] = vec3[]({string.Join(", ",middles.Select(Vec))});\n")
                +$"#define WHEEL_POSITION {names.Item1}\n#define WHEEL_NORMAL {names.Item2}\n#include \"{(file.Contains('/')?"":"pilot/")}rover-wheel.glsl\"\n#define {names.Item1} wheelPosition()\n#define {names.Item2} wheelNormal()\n{main}",StringComparison.Ordinal);
            static string Vec(System.Numerics.Vector3 v)=>FormattableString.Invariant($"vec3({v.X:F7}, {v.Y:F7}, {v.Z:F7})");
        });

    /// <summary>Which wheel, and how far it has turned, in the one number of the push constants that a robot does not use.</summary>
    public static float RolledWheel(int wheel,float roll)=>(16*wheel)+8+roll;

    // The functions of mars-clouds.glsl that can color the sky pass in place of dustySky. They need the atmosphere.
    public const string RegionalLithologyVariable = "PLANETARY_REGIONAL_LITHOLOGY";
    public const string ScopeFootprintVariable = "PLANETARY_SCOPE_FOOTPRINT";
    public const string ScopeRegolithVariable = "PLANETARY_SCOPE_REGOLITH";
    public const string DirectionalSoilVariable = "PLANETARY_DIRECTIONAL_SOIL";
    public const string CloudySky="cloudySky", CloudProbe="cloudProbe", MovingCloudySky="movingCloudySky";

    public static byte[] Terrain(string root,bool dust,bool grain,bool centerTap=false,bool probe=false,bool shift=false,bool soil=false,bool relief=false,bool atmosphere=false,string? cloudSky=null,bool geologyPocketMaterial=false,string skyHue="") =>
        ShaderSources.Compile(PathOf(root,"jezero-look.frag"),ShaderKind.FragmentShader,source =>
            WithDefines(source,
                $"#define JEZERO_CONFIGURED\n#define JEZERO_DUST {Literal(dust)}\n#define JEZERO_GRAIN {Literal(grain)}\n" +
                $"#define JEZERO_CENTER_TAP {Literal(centerTap)}\n#define JEZERO_PROBE {Literal(probe)}\n#define JEZERO_SHADOW_SHIFT {(shift?"0.5":"0.0")}\n" + (cloudSky == MovingCloudySky ? "#define WEATHER_MOVING_CLOUDS\n" : "") + (cloudSky is not null && Environment.GetEnvironmentVariable("PLANETARY_MARS_CLOUDS") == "2" ? "#define CLOUDY_DAY\n" : "") +
                (Environment.GetEnvironmentVariable(RegionalLithologyVariable)=="1" && !probe ? "#define REGIONAL_LITHOLOGY\n" : "") +
                (soil && Environment.GetEnvironmentVariable(ScopeFootprintVariable) == "1" &&
                    Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") is not ("mask" or "ids") ? "#define SCOPE_FOOTPRINT\n" : "") +
                (soil && Environment.GetEnvironmentVariable(ScopeRegolithVariable)=="1" &&
                    Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") is not ("mask" or "ids") ? "#define SCOPE_REGOLITH\n" : "") +
                (soil && !probe && Environment.GetEnvironmentVariable(DirectionalSoilVariable)=="1" &&
                    Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") is not ("mask" or "ids") ? "#define DIRECTIONAL_SOIL\n" : ""))
            .Replace("// @DaySkyGradient.DustTransitionGlsl@",DaySkyGradient.DustTransitionGlsl,StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_DECLARATIONS@",atmosphere?DaySkyGradient.PalettesGlsl+"\n#include \"mars-atmosphere.glsl\""+(cloudSky is null?"":"\n#include \"mars-clouds.glsl\""):"",StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_SKY@",atmosphere?$"if (isSkyPass()) {{ outColor = vec4({cloudSky??"dustySky"}(normalize(viewRay(vPos.xy)), -normalize(pc.LightDepth.xyz)){skyHue}, 1.0); return; }}":"",StringComparison.Ordinal)
            .Replace("// @ATMOSPHERE_BLEND@",atmosphere?"litTerrain = throughAir(litTerrain, toSun);":"",StringComparison.Ordinal)
            .Replace("// @SOIL_DECLARATIONS@",soil?(relief?PebbleLayout.Glsl+RockLook.Glsl+(geologyPocketMaterial?GeologyPocketMaterial.Glsl:""):"")+GravelPrototype.Chosen?.Glsl+"#include \"local-soil.glsl\"":"",StringComparison.Ordinal)
            .Replace("// @SOIL_BLEND@",soil?"litTerrain = localSurface(litTerrain,n,toSun,visibility,sky);":"",StringComparison.Ordinal));

    /// <summary>The same look with one site's bricks in place of the local soil. Constants come first, so none has a default.</summary>
    public static byte[] SiteTerrain(string root,string constants,string blend,bool atmosphere,string more="") =>
        ShaderSources.Compile(PathOf(root,"jezero-look.frag"),ShaderKind.FragmentShader,source =>
        {
            const string declarations="// @SOIL_DECLARATIONS@", at="// @SOIL_BLEND@";
            if(!source.Contains(declarations,StringComparison.Ordinal)||!source.Contains(at,StringComparison.Ordinal))
                throw new InvalidDataException("The pilot shader no longer has the soil's two insertion points.");
            return WithDefines(source,"#define JEZERO_CONFIGURED\n#define JEZERO_DUST false\n#define JEZERO_GRAIN false\n#define JEZERO_CENTER_TAP false\n#define JEZERO_PROBE false\n#define JEZERO_SHADOW_SHIFT 0.0\n")
                .Replace("// @DaySkyGradient.DustTransitionGlsl@",DaySkyGradient.DustTransitionGlsl,StringComparison.Ordinal)
                .Replace("// @ATMOSPHERE_DECLARATIONS@",atmosphere?DaySkyGradient.PalettesGlsl+"\n#include \"mars-atmosphere.glsl\"":"",StringComparison.Ordinal)
                .Replace("// @ATMOSPHERE_BLEND@",atmosphere?"litTerrain = throughAir(litTerrain, toSun);":"",StringComparison.Ordinal)
                .Replace(declarations,constants+"#include \"site/site-bricks.glsl\""+(more.Length==0?"":"\n"+more),StringComparison.Ordinal)
                .Replace(at,$"litTerrain = {blend};",StringComparison.Ordinal);
        });

    // #version must remain the first directive; inject generated definitions immediately after it.
    private static string WithDefines(string source, string definitions)
    {
        var newline = source.IndexOf('\n');
        if (!source.StartsWith("#version ", StringComparison.Ordinal) || newline < 0)
            throw new InvalidDataException("The pilot shader must begin with its GLSL #version.");
        return source.Insert(newline + 1, definitions);
    }

    public static byte[] IngenuityFragment(string root,int? probeLayer,bool detailedEnvironment,bool sceneEnvironment=false,bool materialProbe=false,bool wheelMaterials=false,bool wheelIds=false,bool bodyMaterials=false,bool bodyIds=false,bool metalIds=false,bool foilMaterials=false,bool roverMetalLiveSky=false) =>
        ShaderSources.Compile(PathOf(root,"ingenuity.frag"),ShaderKind.FragmentShader,source =>
        {
            var layer = probeLayer is { } n ? FormattableString.Invariant($"{n}.0") : "material";
            if(roverMetalLiveSky)
            {
                const string main="void main()", ambient="vec3 ambient = diffuseSky + fill*schlick(f0,nv);";
                if(!source.Contains(main,StringComparison.Ordinal)||!source.Contains(ambient,StringComparison.Ordinal))
                    throw new InvalidDataException("Missing rover live-sky reflection insertion point.");
                source=source.Replace(main,DaySkyGradient.PalettesGlsl+"\n#include \"mars-atmosphere.glsl\"\n#include \"rover-metal-sky.glsl\"\n"+main,StringComparison.Ordinal)
                    .Replace(ambient,"fill = sceneMetalSkyFill(fill,reflect(-v,n),l,rough,metal);\n    "+ambient,StringComparison.Ordinal);
            }
            return WithDefines(source,
                $"#define INGENUITY_LAYER {layer}\n#define INGENUITY_PROBE {Literal(probeLayer is not null||materialProbe)}\n" +
                $"#define INGENUITY_ENVIRONMENT {Literal(detailedEnvironment)}\n#define INGENUITY_SCENE_ENVIRONMENT {Literal(sceneEnvironment)}\n" +
                (wheelMaterials?"#define ROVER_WHEEL_MATERIALS\n":"")+
                (wheelIds?"#define ROVER_WHEEL_IDS\n":"")+
                (bodyMaterials?"#define ROVER_BODY_MATERIALS\n":"")+
                (bodyIds?"#define ROVER_BODY_IDS\n":"")+(metalIds?"#define ROVER_METAL_IDS\n":"")+
                (foilMaterials?"#define ROVER_FOIL_MATERIALS\n":""));
        });

    public const string RoverMetalLiveSkyVariable="PLANETARY_ROVER_METAL_LIVE_SKY";
    public static byte[] RoverMetalFragment(string root,string? probe,bool foil,bool liveSky) =>
        IngenuityFragment(root,null,probe is null,true,materialProbe:probe=="values",bodyMaterials:true,metalIds:probe=="ids",foilMaterials:foil,roverMetalLiveSky:liveSky && probe is null);
    // Keep ID and numeric probes bit-identical even when reflection is requested.
    public static byte[] WheelFragment(string root, string? probe, bool prefilteredReflection) =>
        IngenuityFragment(root,null,prefilteredReflection && probe is null,sceneEnvironment:true,
            materialProbe:probe=="values",wheelMaterials:true,wheelIds:probe=="ids");

    // The probe draws the pixels the dust may change instead of the dust.
    public static byte[] DustDevilVertex(string root, bool moving) =>
        ShaderSources.Compile(PathOf(root,"dust-devil.vert"), ShaderKind.VertexShader,
            source => moving ? WithDefines(source,"#define WEATHER_MOVING_DUST\n") : source);

    public static byte[] DustDevilFragment(string root,bool probe,bool gust=false) =>
        ShaderSources.Compile(PathOf(root,"dust-devil.frag"),ShaderKind.FragmentShader,source =>
            WithDefines(source,$"#define DUST_DEVIL_PROBE {Literal(probe)}\n" + (gust ? "#define DUST_DEVIL_GUST\n" : "")));

    public static byte[] MonocycleFragment(string root,bool detailed=false,bool character=false) =>
        ShaderSources.Compile(PathOf(root,"monocycle.frag"),ShaderKind.FragmentShader,source=>
        {
            const string marker="// @MONOCYCLE_MATERIAL_PALETTE@";
            if(!source.Contains(marker,StringComparison.Ordinal))throw new InvalidDataException("Missing procedural monocycle material palette seam.");
            return source.Replace(marker,MonocyclePrototype.Palette(detailed,character),StringComparison.Ordinal);
        });
    private static string Literal(bool value)=>value?"true":"false";
}
