namespace PlanetaryExpeditions;

/// <summary>Negotiates only the Vulkan core API level. Extensions, features and
/// shader targets are separate contracts and are deliberately not inferred.</summary>
internal static class VulkanApiPolicy
{
    internal const string Variable="PLANETARY_VULKAN_API";
    internal const int Version13=(1<<22)|(3<<12),Version14=(1<<22)|(4<<12);
    internal readonly record struct Version(int Variant,int Major,int Minor,int Patch)
    {
        internal static Version Decode(int raw)=>new((int)((uint)raw>>29),(raw>>22)&127,(raw>>12)&1023,raw&4095);
        internal bool AtLeast(int major,int minor)=>Variant==0&&(Major>major||Major==major&&Minor>=minor);
        public override string ToString()=>Variant==0?$"{Major}.{Minor}.{Patch}":$"variant {Variant}, {Major}.{Minor}.{Patch}";
    }
    internal readonly record struct Selection(int Requested,int? Loader,string Reason)
    {
        internal string RequestedText=>Version.Decode(Requested).ToString();
        internal string LoaderText=>Loader is {} raw?Version.Decode(raw).ToString():"unknown (legacy request)";
    }
    internal static Selection Select(int? loader,string? preference)
    {
        if(preference is not (null or "" or "auto" or "1.3" or "1.4"))
            throw new InvalidDataException($"{Variable}='{preference}': expected auto, 1.3 or 1.4.");
        if(loader is not {} raw)return new(Version13,null,"loader version unavailable; preserve previous 1.3 request");
        var v=Version.Decode(raw);
        if(!v.AtLeast(1,3))throw new NotSupportedException($"Vulkan loader {v} does not support the renderer's previous 1.3 API request.");
        if(preference=="1.3")return new(Version13,raw,"explicit baseline for comparison");
        return v.AtLeast(1,4)?new(Version14,raw,"loader supports Vulkan 1.4"):
            new(Version13,raw,"loader supports 1.3 but not 1.4; baseline fallback");
    }
    // The instance can request 1.4 while an individual physical device supports
    // only 1.3. Report the core level usable on the selected device, not a feature grant.
    internal static Version Effective(Selection selected,int device)
    {
        var requested=Version.Decode(selected.Requested);var physical=Version.Decode(device);
        return physical.AtLeast(requested.Major,requested.Minor)?requested:physical with {Patch=0};
    }
}
