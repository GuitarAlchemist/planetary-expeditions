using System.Diagnostics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace PlanetaryExpeditions;

internal sealed unsafe partial class VulkanRenderer
{
    private VkPipelineCache pipelineCache;
    private bool cacheCreated;
    private PipelineCacheIdentity? pipelineCacheIdentity;
    private string? pipelineCachePath;
    private Stopwatch? cacheStartupClock;
    private double cachePipelineMs;
    private int cachePipelineCount;
    private bool cacheFirstFrameReported;

    private void InitializePipelineCache()
    {
        if(!PipelineCacheFile.Enabled(Environment.GetEnvironmentVariable(PipelineCacheFile.Variable))) return;
        cacheStartupClock = Stopwatch.StartNew();
        var properties = physical.GetProperties();
        var uuid = Convert.ToHexString(new ReadOnlySpan<byte>(properties.PipelineCacheUUID,16));
        var id = new PipelineCacheIdentity(unchecked((uint)properties.VendorID),unchecked((uint)properties.DeviceID),unchecked((uint)properties.DriverVersion),uuid);
        pipelineCacheIdentity = id;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(string.IsNullOrEmpty(local)) return;
        var path = Path.Combine(local,"PlanetaryExpeditions","vulkan-cache-v1",id.FileName);
        pipelineCachePath = path;
        byte[]? initial = null;
        try { initial = PipelineCacheFile.Load(path,id); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        { Console.WriteLine($"PIPELINE CACHE read: {e.GetType().Name}; empty"); }
        try
        {
            fixed(byte* bytes = initial)
                pipelineCache = device.CreatePipelineCache(new VkPipelineCacheCreateInfo {
                    InitialDataSize=(nuint)(initial?.Length ?? 0), InitialData=bytes
                },null);
            cacheCreated = true;
            Console.WriteLine($"PIPELINE CACHE {(initial is null ? "cold" : "seeded")} bytes={initial?.Length ?? 0} init_ms={cacheStartupClock.Elapsed.TotalMilliseconds:F2}");
        }
        catch(Exception e)
        {
            Console.WriteLine($"PIPELINE CACHE seed rejected ({e.GetType().Name}); trying empty");
            try { pipelineCache = device.CreatePipelineCache(new VkPipelineCacheCreateInfo(),null); cacheCreated = true; }
            catch(Exception retry) { Console.WriteLine($"PIPELINE CACHE disabled ({retry.GetType().Name})"); }
        }
    }

    private void PipelineCompiled(long start)
    {
        if(cacheStartupClock is null) return;
        cachePipelineCount++;
        cachePipelineMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private void ReportPipelineCacheFirstFrame()
    {
        if(cacheStartupClock is null || cacheFirstFrameReported) return;
        cacheFirstFrameReported = true;
        Console.WriteLine($"PIPELINE CACHE device_to_first_present_ms={cacheStartupClock.Elapsed.TotalMilliseconds:F2} pipelines={cachePipelineCount} create_ms={cachePipelineMs:F2}");
    }

    private void DisposePipelineCache()
    {
        if(pipelineCacheIdentity is null || !cacheCreated || pipelineCachePath is null) return;
        try
        {
            var length = device.GetPipelineCacheData_Count(pipelineCache);
            if(length is >= 32 and <= PipelineCacheFile.MaxPayload)
            {
                var bytes = new byte[(int)length];
                var size = (nuint)length;
                var result = device.GetPipelineCacheData_Write(pipelineCache,bytes);
                if(result == VkResult.Success)
                {
                    PipelineCacheFile.Save(pipelineCachePath,pipelineCacheIdentity,bytes);
                    Console.WriteLine($"PIPELINE CACHE saved bytes={length} pipelines={cachePipelineCount} create_ms={cachePipelineMs:F2}");
                }
                else Console.WriteLine($"PIPELINE CACHE save skipped ({result})");
            }
            else Console.WriteLine($"PIPELINE CACHE save skipped (size {length})");
        }
        catch(Exception e) { Console.WriteLine($"PIPELINE CACHE save skipped ({e.GetType().Name})"); }
        finally { device.DestroyPipelineCache(pipelineCache,null); pipelineCache = default; cacheCreated = false; }
    }
}
