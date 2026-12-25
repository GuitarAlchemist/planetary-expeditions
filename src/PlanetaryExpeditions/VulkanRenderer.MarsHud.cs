using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private int MarsHudCapacity => TvHud.Enabled(Environment.GetEnvironmentVariable(TvHud.Variable))?262144:Environment.GetEnvironmentVariable(LocationPopover.Variable)=="1" ? 98304 : compactSectorVertices.Length==0 ? 32768 : 65536;
    private sealed record MarsHudBuffer(VkBuffer Buffer, VkDeviceMemory Memory, nint Address);
    private readonly MarsHudBuffer?[] marsHudBuffers = new MarsHudBuffer?[FramesInFlight];
    private readonly Vertex[]?[] marsHudUploaded = new Vertex[]?[FramesInFlight];
    private MarsHudSample? marsHudSample;
    private LocationDetailsSample? locationDetails;
    private bool LocationMapOpen => locationDetails is {World:LocationWorld.Mars,Open:true};
    private Vertex[] locationVertices=[];
    private Vertex[] castEntryVertices=[];
    private (int Width,int Height,bool Visible)? castEntryLayout;
    private readonly Lazy<MarsTopography?> mapTopography=new(MarsTopography.FromEnvironment);
    private Vertex[] marsHudVertices = [];
    private Vertex[] compactSectorVertices=[];
    private ScopeRangeSample? scopeRangeSample;
    private Vertex[] scopeRangeVertices=[];
    private ScopeBearingSample? scopeBearingSample;
    private Vertex[] scopeBearingVertices=[];
    private TvHudSample? tvHudSample;
    private string? tvRange;
    private Vertex[] tvHudVertices=[];
    private RegionalMissionSample? regionalMissionSample;
    private Vertex[] regionalMissionVertices=[];
    private MonocycleHudSample? monocycleHudSample;private Vertex[] monocycleHudVertices=[];
    private Vertex[] forwardHudVertices=[];private int marsHudOpaqueCount;private VkPipeline? forwardHudPipeline;
    internal void SetMonocycleHud(MonocycleHudSample sample)
    {
        if(sample==monocycleHudSample)return;
        monocycleHudSample=sample;monocycleHudVertices=MonocycleHud.Build(sample);
        forwardHudVertices=MonocycleForwardHud.Build(sample);
        if(forwardHudVertices.Length>0&&forwardHudPipeline is null)
        {
            var vertex=Shader(device,ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"terrain.vert"),ShaderKind.VertexShader));
            try
            {
                var fragment=Shader(device,ShaderSources.Compile(PilotShaderSources.PathOf(ShaderSources.Folder,"monocycle-forward-hud.frag"),ShaderKind.FragmentShader));
                try{forwardHudPipeline=Pipeline(device,layout,renderPass,vertex,fragment,veil:true);}
                finally{device.DestroyShaderModule(fragment,null);}
            }
            finally{device.DestroyShaderModule(vertex,null);}
        }
        RebuildMarsHud();
    }
    private Vertex[] tvBackplateVertices=[];
    private int backplateCount;
    private VkPipeline? tvBackplatePipeline;
    private (int,int) compactSectorSize;

    internal void SetCompactSectorHud()
    {
        if(compactSectorSize==Size&&compactSectorVertices.Length!=0)return;
        if(compactSectorVertices.Length==0&&marsHudBuffers.Any(buffer=>buffer is not null))
            throw new InvalidOperationException("Compact sector HUD must be enabled before the first upload.");
        compactSectorVertices=CompactSectorHud.Build(Size.Width,Size.Height);
        compactSectorSize=Size;
        RebuildMarsHud();
        Console.WriteLine($"COMPACT SECTOR HUD: {compactSectorVertices.Length} real-font vertices; illustrative / assumed / unknown remain explicit.");
    }

    internal void SetMarsHud(MarsHudSample? sample)
    {
        if (sample == marsHudSample) return;
        marsHudSample = sample;
        RebuildMarsHud();
    }
    internal void SetScopeRangeHud(ScopeRangeSample? sample)
    {
        if(sample==scopeRangeSample)return;
        scopeRangeSample=sample;
        scopeRangeVertices=sample is {} value?ScopeRangeReadout.Build(value):[];
        RebuildMarsHud();
    }

    internal void SetTvHud(TvHudSample? sample)
    {
        var range=sample is {Mode:TvHudMode.Telescope}?scopeRangeSample?.Text:null;
        if(sample==tvHudSample&&range==tvRange)return;
        tvHudSample=sample;tvRange=range;
        tvHudVertices=sample is {} value?TvHud.Build(value,range,nativeGlyphs:true):[];
        tvBackplateVertices=sample is {} panel?[..TvHud.BottomBackplates(panel,range),..TvHud.NativeGlyphs(panel,range)]:[];
        RebuildMarsHud();
    }

    internal void SetScopeBearingHud(ScopeBearingSample? sample)
    {
        if(sample==scopeBearingSample)return;
        scopeBearingSample=sample;
        scopeBearingVertices=sample is {} value?ScopeBearingReadout.Build(value):[];
        RebuildMarsHud();
    }

    internal void SetLocationDetails(LocationDetailsSample? sample)
    {
        if(sample==locationDetails)return;
        locationDetails=sample;
        locationVertices=sample is {} value?LocationDetailsOverlay.Build(value,value is {World:LocationWorld.Mars,Open:true}?mapTopography.Value:null):[];
        RebuildMarsHud();
    }
    internal void SetCastEntryHud(bool visible)
    {
        if(!visible&&castEntryVertices.Length==0)return;
        var layout=(Size.Width,Size.Height,visible);
        if(castEntryLayout==layout)return;
        castEntryLayout=layout;
        castEntryVertices=visible?CastEntry.BuildBadge(Size.Width,Size.Height):[];
        RebuildMarsHud();
    }
    internal void SetRegionalMissionHud(RegionalMissionSample sample)
    {
        if(sample==regionalMissionSample)return;regionalMissionSample=sample;regionalMissionVertices=RegionalMissionHud.Build(sample);RebuildMarsHud();
    }
    private void RebuildMarsHud()
    {
        backplateCount=0;
        var globe=marsHudSample is { } hud?MarsGlobeOverlay.Build(hud):[];
        marsHudVertices=compactSectorVertices.Length==0||locationDetails is {World:LocationWorld.Mars,Open:true,Height:<490}?globe:[..compactSectorVertices,..globe];
        if(scopeRangeVertices.Length>0)marsHudVertices=[..marsHudVertices,..scopeRangeVertices];
        if(scopeBearingVertices.Length>0)marsHudVertices=[..marsHudVertices,..scopeBearingVertices];
        if(locationDetails is {World:not LocationWorld.Mars}) marsHudVertices=locationVertices;
        else if(locationVertices.Length>0) marsHudVertices=LocationMapOpen?[..locationVertices,..marsHudVertices]:[..marsHudVertices,..locationVertices];
        // Keep the actionable location badge, but replace small duplicate telemetry and
        // compact-sector lower corner during the TV presentation. Menus retain stock rendering.
        if(tvHudVertices.Length>0&&locationDetails is not {Open:true})
        {
            marsHudVertices=[..tvHudVertices,..locationVertices];
            backplateCount=tvBackplateVertices.Length;
        }
        if(castEntryVertices.Length>0&&tvHudVertices.Length==0)marsHudVertices=[..castEntryVertices,..marsHudVertices];
        if(regionalMissionVertices.Length>0)marsHudVertices=[..marsHudVertices,..regionalMissionVertices];
        if(monocycleHudVertices.Length>0)marsHudVertices=[..marsHudVertices,..monocycleHudVertices];
        marsHudOpaqueCount=marsHudVertices.Length;
        if(backplateCount>0)marsHudVertices=[..marsHudVertices,..tvBackplateVertices];
        if(forwardHudVertices.Length>MarsHudCapacity-marsHudOpaqueCount-backplateCount&&monocycleHudSample is {} sample)
            forwardHudVertices=MonocycleForwardHud.Build(sample,Math.Max(0,MarsHudCapacity-marsHudOpaqueCount-backplateCount));
        if(forwardHudVertices.Length>0)marsHudVertices=[..marsHudVertices,..forwardHudVertices];
        if (marsHudVertices.Length > MarsHudCapacity) throw new InvalidOperationException("Mars HUD exceeds vertex budget.");
    }

    // Update only the slot whose fence has completed; no device-idle wait or recurring GPU allocation.
    private void PrepareMarsHud(int slot)
    {
        if (marsHudVertices.Length == 0 || ReferenceEquals(marsHudUploaded[slot], marsHudVertices)) return;
        var buffer = marsHudBuffers[slot] ??= CreateMarsHudBuffer();
        marsHudVertices.AsSpan().CopyTo(new Span<Vertex>((Vertex*)buffer.Address, marsHudVertices.Length));
        marsHudUploaded[slot] = marsHudVertices;
    }

    private MarsHudBuffer CreateMarsHudBuffer()
    {
        var size = new ByteSize((nuint)(MarsHudCapacity * sizeof(Vertex)));
        var buffer = device.CreateBuffer(new VkBufferCreateInfo { Size = size, Usage = VkBufferUsageFlags.VertexBufferBit, SharingMode = VkSharingMode.Exclusive }, null);
        VkDeviceMemory? memory = null;
        try
        {
            var allocation = AllocateForVertices(buffer);
            memory = allocation;
            device.BindBufferMemory(buffer, allocation, memoryOffset: ByteSize.Zero);
            var address = device.MapMemory<Vertex>(new MapInfo(allocation) { Region = new MapRegion { Size = size } });
            return new(buffer, allocation, (nint)address);
        }
        catch
        {
            device.DestroyBuffer(buffer, null);
            if (memory is { } value) device.FreeMemory(value, null);
            throw;
        }
    }

    private void DrawMarsHud(CommandBuffer cb)
    {
        if (marsHudVertices.Length==0 || (exploreHud is not null&&compactSectorVertices.Length==0) || (moonDestination is not null && locationDetails is not { World:not LocationWorld.Mars }&&tvHudVertices.Length==0)) return;
        var buffer = marsHudBuffers[frame % FramesInFlight]!;
        cb.BindVertexBuffer(0,buffer.Buffer);
        if(marsHudOpaqueCount>0)cb.Draw(marsHudOpaqueCount,1,0,0);
        if(backplateCount>0&&tvBackplatePipeline is {} tvVeil)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,tvVeil);
            cb.Draw(backplateCount,1,marsHudOpaqueCount,0);
        }
        if(forwardHudVertices.Length>0&&forwardHudPipeline is {} veil&&!Wireframe)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics,veil);
            cb.Draw(forwardHudVertices.Length,1,marsHudOpaqueCount+backplateCount,0);
        }
        cb.BindPipeline(VkPipelineBindPoint.Graphics,Wireframe ? wirePipeline!.Value : moonDestination is not null ? airlessPipeline : pipeline);
    }

    private void InitializeTvBackplates()
    {
        if(!TvHud.Enabled(Environment.GetEnvironmentVariable(TvHud.Variable)))return;
        var fragment=Shader(device,ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"hud-backplate.frag"),ShaderKind.FragmentShader));
        try {tvBackplatePipeline=Pipeline(device,layout,renderPass,vertexModule,fragment,veil:true);}
        finally {device.DestroyShaderModule(fragment,null);}
    }

    private void DestroyMarsHud()
    {
        if(forwardHudPipeline is {} veil)device.DestroyPipeline(veil,null);
        if(tvBackplatePipeline is {} tvVeil)device.DestroyPipeline(tvVeil,null);
        foreach(var buffer in marsHudBuffers)
        {
            if(buffer is null) continue;
            device.UnmapMemory(buffer.Memory);
            device.DestroyBuffer(buffer.Buffer,null);
            device.FreeMemory(buffer.Memory,null);
        }
    }
}
