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
    private readonly PinnedFolder? _under;
    private readonly List<FileStream> _open = [];
    private readonly Dictionary<string, byte[]> _bytes = [];
    private const int Block = 4 << 20; // read before looking again whether to stop

    /// <summary>For the checks: called on the reading thread after each block, with the file's name and how much of it was read.</summary>
    [ThreadStatic] internal static Action<string, int>? BlockRead;

    /// <param name="under">Read for a name this folder does not hold: a few newer files over a whole folder that stays as it is. Its owner closes it.</param>
    public PinnedFolder(string folder, IEnumerable<PinnedFile> files, CancellationToken stop = default, PinnedFolder? under = null)
    {
        stop.ThrowIfCancellationRequested();
        (_folder, _under) = (folder, under);
        try
        {
            Straight(folder);
            foreach (var file in files)
            {
                stop.ThrowIfCancellationRequested();
                _bytes.Add(file.Name, Read(file, stop));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string PathOf(string name) => _bytes.ContainsKey(name) ? Path.Combine(_folder, name) : throw new InvalidDataException($"the app knows no file called {name}");

    public byte[] Bytes(string name) => _bytes.TryGetValue(name, out var bytes) ? bytes : _under is not null ? _under.Bytes(name) : throw new InvalidDataException($"the app knows no file called {name}");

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

    /// <summary>One file that may be any of a few, and which one it is.</summary>
    public static (byte[] Bytes, PinnedForm Form) ReadOne(string path, IReadOnlyCollection<PinnedForm> forms, CancellationToken stop = default)
    {
        using var stream = OpenStraight(path);
        return Read(stream, Path.GetFileName(path), forms, stop);
    }

    /// <summary>A file that is not known yet, or that a person may change while the app runs: no link, and never longer than it may be.</summary>
    public static byte[] ReadUpTo(string path, int mostBytes)
    {
        using var stream = OpenStraight(path);
        if (stream.Length > mostBytes) throw new InvalidDataException($"{Path.GetFileName(path)} is longer than {mostBytes} bytes");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private byte[] Read(PinnedFile file, CancellationToken stop)
    {
        if (Path.GetFileName(file.Name) != file.Name) throw new InvalidDataException("a file is named, not placed elsewhere");
        var stream = OpenStraight(Path.Combine(_folder, file.Name));
        _open.Add(stream);
        return Read(stream, file.Name, file.Forms, stop).Bytes;
    }

    private static FileStream OpenStraight(string path)
    {
        Straight(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        try { Straight(path); } // again, now that it can no longer be replaced
        catch
        {
            stream.Dispose();
            throw;
        }

        return stream;
    }

    private static (byte[] Bytes, PinnedForm Form) Read(FileStream stream, string name, IReadOnlyCollection<PinnedForm> forms, CancellationToken stop)
    {
        var length = stream.Length;
        if (!forms.Any(f => f.Bytes == length)) throw new InvalidDataException($"{name} is not the file the app knows: {length} bytes");
        var bytes = new byte[(int)length];
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var at = 0; at < bytes.Length; at += Block)
        {
            stop.ThrowIfCancellationRequested();
            var block = bytes.AsSpan(at, Math.Min(Block, bytes.Length - at));
            stream.ReadExactly(block);
            sum.AppendData(block);
            BlockRead?.Invoke(name, at + block.Length);
        }

        stop.ThrowIfCancellationRequested();
        var hash = Convert.ToHexStringLower(sum.GetHashAndReset());
        return forms.FirstOrDefault(f => f.Bytes == length && f.Sha256 == hash) is { } form ? (bytes, form) : throw new InvalidDataException($"{name} is not the file the app knows");
    }
}
