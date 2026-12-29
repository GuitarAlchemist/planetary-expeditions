using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>A file the app knows to the byte. A text file has two forms when its writer ends lines as the system does.</summary>
internal sealed record PinnedFile(string Name, params PinnedForm[] Forms);

internal sealed record PinnedForm(int Bytes, string Sha256);

/// <summary>
/// The files of a place, opened once and kept open while it is read: on Windows nobody can change, move or replace one in
/// the meantime. A length is compared before a byte is read or set aside for it. Links and junctions are refused, in the
/// folder and in every folder above it.
/// </summary>
internal sealed class PinnedFolder : IDisposable
{
    private readonly string _folder;
    private readonly List<FileStream> _open = [];
    private readonly Dictionary<string, byte[]> _bytes = [];

    public PinnedFolder(string folder, IEnumerable<PinnedFile> files)
    {
        _folder = folder;
        try
        {
            Straight(folder);
            foreach (var file in files) _bytes.Add(file.Name, Read(file));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string PathOf(string name) => _bytes.ContainsKey(name) ? Path.Combine(_folder, name) : throw new InvalidDataException($"the app knows no file called {name}");

    public byte[] Bytes(string name) => _bytes.TryGetValue(name, out var bytes) ? bytes : throw new InvalidDataException($"the app knows no file called {name}");

    public void Dispose() => _open.ForEach(f => f.Dispose());

    /// <summary>Refuses a path that is not whole, not on a disk of this computer, or that goes through a link or a junction.</summary>
    public static void Straight(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetFullPath(path) != path) throw new InvalidDataException("not a plain path on a local disk");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed) throw new InvalidDataException("not a fixed local disk");
        for (var at = path; at is not null; at = Path.GetDirectoryName(at))
        {
            if (File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException($"{Path.GetFileName(at)} is a link or a junction");
        }
    }

    private byte[] Read(PinnedFile file)
    {
        if (Path.GetFileName(file.Name) != file.Name) throw new InvalidDataException("a file is named, not placed elsewhere");
        var path = Path.Combine(_folder, file.Name);
        Straight(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        _open.Add(stream);
        Straight(path); // again, now that it can no longer be replaced
        var length = stream.Length;
        if (!file.Forms.Any(f => f.Bytes == length)) throw new InvalidDataException($"{file.Name} is not the file the app knows: {length} bytes");
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return file.Forms.Any(f => f.Bytes == length && f.Sha256 == hash) ? bytes : throw new InvalidDataException($"{file.Name} is not the file the app knows");
    }
}
