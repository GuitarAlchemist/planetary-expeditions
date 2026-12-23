using System.Globalization;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

/// <summary>Opt-in GPU times: PLANETARY_GPU_TIMES names a CSV file, written when the app closes. Off, nothing is recorded.</summary>
internal sealed unsafe partial class VulkanRenderer
{
    internal int RenderedFrames => frame;
    private const int Stamps = 3; // the frame's start, after the shadow map, the frame's end
    private static readonly string? GpuTimesPath = Environment.GetEnvironmentVariable("PLANETARY_GPU_TIMES") is { Length: > 0 } path ? path : null;
    private readonly List<(int FrameId, ulong[] Times)> gpuTimes = [];
    private VkQueryPool stampPool;

    // Reads the slot's last frame, whose fence has been waited for, and makes room for the next one.
    private void BeginStamps(CommandBuffer cb, int slot)
    {
        if (GpuTimesPath is null) return;
        if (frame == 0) stampPool = device.CreateQueryPool(new VkQueryPoolCreateInfo { QueryType = VkQueryType.Timestamp, QueryCount = Stamps * FramesInFlight }, null);
        if (frame >= FramesInFlight)
        {
            var times = new ulong[Stamps];
            device.GetQueryPoolResults(stampPool, slot * Stamps, Stamps, MemoryMarshal.AsBytes(times.AsSpan()), new ByteSize64(sizeof(ulong)), VkQueryResultFlags._64Bit | VkQueryResultFlags.WaitBit);
            gpuTimes.Add((frame - FramesInFlight, times));
        }
        cb.ResetQueryPool(stampPool, slot * Stamps, Stamps);
        Stamp(cb, 0);
    }

    private void Stamp(CommandBuffer cb, int which)
    {
        if (GpuTimesPath is not null) cb.WriteTimestamp(VkPipelineStageFlags.BottomOfPipeBit, stampPool, ((frame % FramesInFlight) * Stamps) + which);
    }

    private void SaveStamps()
    {
        if (GpuTimesPath is null || frame == 0) return;
        var unit = physical.GetProperties().Limits.TimestampPeriod / 1e6; // ticks to milliseconds
        File.WriteAllLines(GpuTimesPath, gpuTimes.Select(row => string.Create(CultureInfo.InvariantCulture,
            $"{row.FrameId},{(row.Times[1] - row.Times[0]) * unit:F6},{(row.Times[2] - row.Times[1]) * unit:F6},{(row.Times[2] - row.Times[0]) * unit:F6}")).Prepend("frame_id,shadow_ms,picture_ms,gpu_ms"));
        device.DestroyQueryPool(stampPool, null);
    }
}
