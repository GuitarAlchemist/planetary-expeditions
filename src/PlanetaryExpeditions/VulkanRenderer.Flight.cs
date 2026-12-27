using System.Numerics;
using Brutal;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private GpuMesh[]? flightParts;
    private readonly FlightPoseBuffer?[,] flightPoses = new FlightPoseBuffer?[FramesInFlight, FlightPresentation.PartCount];
    private FlightPresentation? sampledFlight;
    private bool sampledFlightActive;
    private readonly FlightLeanTracker flightLean=new();
    private VkPipeline? flightColorPipeline, flightShadowPipeline, flightWirePipeline;
    private sealed record FlightPoseBuffer(VkBuffer Buffer, VkDeviceMemory Memory, nint Address);

    public bool FlightInstanced => flightParts is not null;

    /// <summary>Upload the three local meshes once. The parked mesh remains the witness before takeoff.</summary>
    public void InitializeFlightParts(Vertex[][] parts)
    {
        if (!FlightPresentation.Enabled || parts.Length == 0)
        {
            if(RotorExposure.StableEnabled)Console.WriteLine("INGENUITY ROTOR stable veil HOLD: actual instanced source parts required; legacy visual unchanged");
            return;
        }
        if (flightParts is not null || parts.Length != FlightPresentation.PartCount || parts.Any(p => p.Length == 0))
            throw new InvalidOperationException("Expected body and two nonempty rotor streams exactly once.");
        if (materialHelicopter is not null && flightMaterialParts is null)
            throw new InvalidOperationException("The parked PBR exhibit is not a flight instance.");
        var uploaded = new List<GpuMesh>();
        try { foreach (var part in parts) uploaded.Add(Upload(part)); }
        catch { foreach (var part in uploaded) Destroy(part); throw; }
        flightParts = uploaded.ToArray();
        for (int slot = 0; slot < FramesInFlight; slot++)
            for (int part = 0; part < FlightPresentation.PartCount; part++)
                flightPoses[slot, part] = CreateFlightPoseBuffer();
        var visibleCode = PilotShaderSources.FlightVertex(ShaderSources.Folder,"flight.vert",FlightPresentation.LeanEnabled);
        var shadowCode = PilotShaderSources.FlightVertex(ShaderSources.Folder,"flight-shadow.vert",FlightPresentation.LeanEnabled);
        var visible = Shader(device, visibleCode);
        VkShaderModule? shadow = null;
        try
        {
            shadow = Shader(device, shadowCode);
            if (AtmosphereEnabled)
            {
                var air = Shader(device, CompilePilotLook(atmosphere:true));
                try { flightColorPipeline = Pipeline(device, layout, renderPass, visible, air, instancePose:true); }
                finally { device.DestroyShaderModule(air, null); }
            }
            else flightColorPipeline = Pipeline(device, layout, renderPass, visible, fragmentModule, instancePose:true);
            flightShadowPipeline = Pipeline(device, layout, shadowPass, shadow.Value, fragment:null, instancePose:true);
            InitializeRotorExposure(parts);
            if (wirePipeline is not null)
                flightWirePipeline = Pipeline(device, layout, renderPass, visible, fragmentModule, VkPolygonMode.Line, instancePose:true);
        }
        finally
        {
            device.DestroyShaderModule(visible, null);
            if (shadow is { } value) device.DestroyShaderModule(value, null);
        }
    }

    private FlightPoseBuffer CreateFlightPoseBuffer()
    {
        var size = new ByteSize((nuint)(FlightPresentation.LeanEnabled?32:16));
        var buffer = device.CreateBuffer(new VkBufferCreateInfo { Size = size, Usage = VkBufferUsageFlags.VertexBufferBit, SharingMode = VkSharingMode.Exclusive }, null);
        VkDeviceMemory? memory = null;
        try
        {
            var allocation = AllocateForVertices(buffer); // host-visible, coherent
            memory = allocation;
            device.BindBufferMemory(buffer, allocation, memoryOffset: ByteSize.Zero);
            var address = device.MapMemory<Vector4>(new MapInfo(allocation) { Region = new MapRegion { Size = size } });
            return new FlightPoseBuffer(buffer, allocation, (nint)address);
        }
        catch
        {
            device.DestroyBuffer(buffer, null);
            if (memory is { } allocated) device.FreeMemory(allocated, null);
            throw;
        }
    }

    /// <summary>Keep only CPU pose data until the reused frame slot's fence is signalled.</summary>
    public void SetFlightPose(DroneFlight flight)
    {
        if (!FlightInstanced) throw new InvalidOperationException("Flight instance meshes not initialized.");
        sampledFlightActive = flight.Active;
        var pose=FlightPresentation.From(flight);
        sampledFlight=FlightPresentation.LeanEnabled?pose with {Tilt=flightLean.Sample(flight.Position,flight.RotorTime,flight.Active)}:pose;
    }

    internal void SetRegionalScoutPose(FlightPresentation? pose){sampledFlight=pose;sampledFlightActive=false;}

    // DrawFrame owns this update, AFTER waiting for its own slot. Both passes read the same 3 pose records.
    private void PrepareFlightPose(int slot)
    {
        if (sampledFlight is not { } pose) return;
        for (int i = 0; i < FlightPresentation.PartCount; i++)
        {
            var address=(Vector4*)flightPoses[slot,i]!.Address;address[0]=pose.Part(i);
            if(FlightPresentation.LeanEnabled){var q=pose.LeanQuaternion;address[1]=new(q.X,q.Y,q.Z,q.W);}
        }
    }

    private void DrawFlightParts(CommandBuffer cb, bool sceneColor, TerrainPush push)
    {
        if (sampledFlight is null || flightParts is not { } parts) return;
        // A static PBR exhibit may be drawn instead; flight and that exhibit are distinct entry points.
        var textured = sceneColor && !Wireframe && flightMaterialParts is not null;
        if (sceneColor && materialHelicopter is not null && !Wireframe && !textured) return;
        if (textured)
        {
            cb.BindPipeline(VkPipelineBindPoint.Graphics, flightMaterialPipeline!.Value);
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,materialPipelineLayout,0,[shadowSet,materialSet],[]);
            cb.PushConstants(materialPipelineLayout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,0,
                new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        }
        var active = sceneColor ? (Wireframe ? flightWirePipeline : flightColorPipeline) : flightShadowPipeline;
        if (!textured) cb.BindPipeline(VkPipelineBindPoint.Graphics, active!.Value);
        var slot = frame % FramesInFlight;
        for (int i = 0; i < parts.Length; i++)
        {
            cb.BindVertexBuffer(1, flightPoses[slot, i]!.Buffer);
            if (i == 0 || !sceneColor || Wireframe || !ActiveRotorExposure)
                Draw(cb, textured ? flightMaterialParts![i] : parts[i]);
            else if ((textured ? materialExposureHubs[i-1] : exposureHubs[i-1]) is {} hub) Draw(cb,hub);
        }
        // Restore the original pipeline for environment, HUD, etc. The push/descriptor layout never changed.
        cb.BindPipeline(VkPipelineBindPoint.Graphics, sceneColor ? (Wireframe ? wirePipeline!.Value : pipeline) : shadowPipeline);
        if(textured)
        {
            cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,layout,0,[shadowSet],[]);
            cb.PushConstants(layout,VkShaderStageFlags.VertexBit|VkShaderStageFlags.FragmentBit,0,
                new ReadOnlySpan<byte>(&push,sizeof(TerrainPush)));
        }
        if (sceneColor && !Wireframe && ActiveRotorExposure)
        {
            DrawRotorExposure(cb);
            cb.BindPipeline(VkPipelineBindPoint.Graphics,pipeline);
        }
    }

    private void DestroyFlightParts()
    {
        DestroyRotorExposure();
        if (flightParts is { } parts) foreach (var part in parts) Destroy(part);
        foreach (var pose in flightPoses)
        {
            if (pose is null) continue;
            device.UnmapMemory(pose.Memory);
            device.DestroyBuffer(pose.Buffer, null);
            device.FreeMemory(pose.Memory, null);
        }
        foreach (var pipeline in new[]{flightColorPipeline, flightShadowPipeline, flightWirePipeline})
            if (pipeline is { } value) device.DestroyPipeline(value, null);
    }
}
