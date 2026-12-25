using System.Buffers.Binary;
using System.Security.Cryptography;
using PlanetaryExpeditions;
var checks = 0;
void Require(bool result, string text)
{
    if (!result) throw new Exception("FAIL "+text);
    checks++;
}
var id = new PipelineCacheIdentity(0x10de,0x2c02,0x44440000,"00112233445566778899AABBCCDDEEFF");
var data = new byte[1000];
new Random(434).NextBytes(data);
BinaryPrimitives.WriteUInt32LittleEndian(data,32);
BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4),1);
BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8),id.Vendor);
BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12),id.Device);
Convert.FromHexString(id.Uuid).CopyTo(data,16);
var envelope = PipelineCacheFile.Pack(id,data);
Require(PipelineCacheFile.Unpack(id,envelope)!.SequenceEqual(data),"roundtrip");
foreach(var value in new string?[]{null,"","0","true","2"," 1","1 "}) Require(!PipelineCacheFile.Enabled(value),"opt-in only");
Require(PipelineCacheFile.Enabled("1"),"opt-in");
foreach(var other in new[]{id with {Vendor=2},id with {Device=3},id with {Driver=4},id with {Uuid=new string('A',32)}})
{
    Require(PipelineCacheFile.Unpack(other,envelope) is null,"identity rejection");
    Require(other.FileName!=id.FileName,"path key");
}
for(int i=0;i<envelope.Length;i++)
{
    var corrupted=(byte[])envelope.Clone(); corrupted[i]^=1;
    Require(PipelineCacheFile.Unpack(id,corrupted) is null,$"corruption byte {i}");
}
for(int i=0;i<envelope.Length;i++)
    Require(PipelineCacheFile.Unpack(id,envelope.AsSpan(0,i)) is null,$"truncation {i}");
Require(PipelineCacheFile.Unpack(id,[..envelope,0]) is null,"trailing data");
// An invalid Vulkan header with a freshly recomputed digest must still be rejected.
var wrong=(byte[])envelope.Clone(); wrong[52]=2;
SHA256.HashData(wrong.AsSpan(48),wrong.AsSpan(16,32));
Require(PipelineCacheFile.Unpack(id,wrong) is null,"header version mutant after repair of digest");
var dir=Path.Combine(Path.GetTempPath(),"planetary-cache-check-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
var path=Path.Combine(dir,id.FileName);
try
{
    PipelineCacheFile.Save(path,id,data);
    Require(PipelineCacheFile.Load(path,id)!.SequenceEqual(data),"file roundtrip");
    data[^1]^=7;
    PipelineCacheFile.Save(path,id,data);
    Require(PipelineCacheFile.Load(path,id)!.SequenceEqual(data),"replacement");
    Require(Directory.GetFiles(dir).Length==1,"no temp leftovers");
    using(var file=File.Create(path)) file.SetLength(PipelineCacheFile.MaxPayload+49L);
    Require(PipelineCacheFile.Load(path,id) is null,"disk allocation bound");
    File.WriteAllBytes(path,[0,1,2]);
    Require(PipelineCacheFile.Load(path,id) is null,"malformed file");
}
finally { File.Delete(path); Directory.Delete(dir); }
// Source lifecycle contract: both opt-in paths share the same graphics pipeline factory.
// No Vulkan instance is opened and no GPU execution is inferred.
var app = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "..", "..", "src", "PlanetaryExpeditions"));
var renderer = File.ReadAllText(Path.Combine(app, "VulkanRenderer.cs"));
var hdr = File.ReadAllText(Path.Combine(app, "Rendering", "VulkanRenderer.HdrComposite.cs"));
var cache = File.ReadAllText(Path.Combine(app, "Rendering", "VulkanRenderer.PipelineCache.cs"));
int At(string source, string token) => source.IndexOf(token, StringComparison.Ordinal);
Require(At(renderer,"InitializePipelineCache();") >= 0 &&
    At(renderer,"InitializeHdrComposite();") > At(renderer,"InitializePipelineCache();"), "cache initialized before HDR pipelines");
Require(hdr.Contains("hdrCompositePipeline=Pipeline(") && hdr.Contains("hdrHudPipeline=Pipeline(") &&
    !hdr.Contains("CreateGraphicsPipelines(") &&
    renderer.Contains("device.CreateGraphicsPipelines(") &&
    renderer.Contains("pipelineCache,"), "HDR composite and HUD use cached factory");
Require(At(cache,"if(!PipelineCacheFile.Enabled(") >= 0 &&
    At(cache,"cacheStartupClock = Stopwatch.StartNew();") > At(cache,"if(!PipelineCacheFile.Enabled(") &&
    cache.Contains("if(cacheStartupClock is null) return;"), "OFF does not create cache or timer");
Require(At(renderer,"DisposePipelineCache();") >= 0 &&
    At(renderer,"device.Dispose();") > At(renderer,"DisposePipelineCache();"), "cache disposed before device");
Console.WriteLine($"PIPELINE CACHE CPU {checks} PASS (no Vulkan device)");

static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
