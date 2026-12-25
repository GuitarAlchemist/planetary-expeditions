using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

internal sealed record PipelineCacheIdentity(uint Vendor, uint Device, uint Driver, string Uuid)
{
    public string FileName => $"{Vendor:x8}-{Device:x8}-{Driver:x8}-{Uuid}.bin";
}

internal static class PipelineCacheFile
{
    public const string Variable = "PLANETARY_PIPELINE_CACHE";
    public const int MaxPayload = 16 * 1024 * 1024;
    private const int Header = 48;
    private const int VulkanHeader = 32;
    private static ReadOnlySpan<byte> Magic => "PEVCACH1"u8;
    public static bool Enabled(string? value) => value == "1";

    public static bool ValidVulkanHeader(PipelineCacheIdentity id, ReadOnlySpan<byte> payload) =>
        payload.Length >= VulkanHeader && payload.Length <= MaxPayload &&
        BinaryPrimitives.ReadUInt32LittleEndian(payload) == VulkanHeader &&
        BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]) == 1 &&
        BinaryPrimitives.ReadUInt32LittleEndian(payload[8..]) == id.Vendor &&
        BinaryPrimitives.ReadUInt32LittleEndian(payload[12..]) == id.Device &&
        Convert.ToHexString(payload.Slice(16,16)) == id.Uuid;

    public static byte[] Pack(PipelineCacheIdentity id, ReadOnlySpan<byte> payload)
    {
        if (!ValidVulkanHeader(id,payload)) throw new InvalidDataException("Invalid Vulkan cache data");
        var result = new byte[Header+payload.Length];
        Magic.CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8),id.Driver);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(12),payload.Length);
        SHA256.HashData(payload,result.AsSpan(16,32));
        payload.CopyTo(result.AsSpan(Header));
        return result;
    }

    public static byte[]? Unpack(PipelineCacheIdentity id, ReadOnlySpan<byte> file)
    {
        if(file.Length < Header+VulkanHeader || file.Length > Header+MaxPayload ||
            !file[..8].SequenceEqual(Magic) || BinaryPrimitives.ReadUInt32LittleEndian(file[8..]) != id.Driver ||
            BinaryPrimitives.ReadInt32LittleEndian(file[12..]) != file.Length-Header) return null;
        var payload = file[Header..];
        if(!ValidVulkanHeader(id,payload) || !SHA256.HashData(payload).AsSpan().SequenceEqual(file.Slice(16,32))) return null;
        return payload.ToArray();
    }

    public static byte[]? Load(string path, PipelineCacheIdentity id)
    {
        using var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(file.Length < Header+VulkanHeader || file.Length > Header+MaxPayload) return null;
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return file.ReadByte() == -1 ? Unpack(id,bytes) : null;
    }

    public static void Save(string path, PipelineCacheIdentity id, byte[] payload)
    {
        var bytes = Pack(id,payload);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var file = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(bytes);
            File.Move(temp,path,overwrite:true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
