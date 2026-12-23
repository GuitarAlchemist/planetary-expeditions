using System.Globalization;
using System.Security.Cryptography;

namespace PlanetaryExpeditions.MsaaCheck;

/// <summary>GPU-free scoring of an existing three-way, fixed-pose capture set; no screenshot is recaptured.</summary>
internal static class CapturedWalkScore
{
    internal const int FrameCount = 30;
    internal sealed record FrameScore(EdgeError Off, EdgeError On);

    internal static FrameScore[] Measure(string off, string on, string reference)
    {
        string[] folders = [.. new[] { off, on, reference }.Select(Path.GetFullPath)];
        if (folders.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3) throw new InvalidDataException("Three distinct capture folders are required.");
        var poses = folders.Select(f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(f, "shadow-walk.csv"))))).ToArray();
        if (poses.Distinct().Count() != 1) throw new InvalidDataException("The three captured walks do not share the same pose/light receipt.");
        var scores = new FrameScore[FrameCount];
        for (var i=0; i<FrameCount; i++)
        {
            string Frame(string folder) => Path.Combine(folder, $"walk-{i:D3}.png");
            var a=Picture.Load(Frame(off)); var b=Picture.Load(Frame(on)); var r=Picture.Load(Frame(reference));
            if (a.Width!=b.Width || a.Height!=b.Height) throw new InvalidDataException("Before/after dimensions differ.");
            var first=EdgeError.Of(a,r); var second=EdgeError.Of(b,r);
            if (first.Edges == 0 || first.Edges != second.Edges) throw new InvalidDataException("No independently identified comparable edge pixels.");
            scores[i]=new(first,second);
        }
        return scores;
    }

    internal static void Write(string path, FrameScore[] scores)
    {
        using var stream=new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var csv=new StreamWriter(stream);
        csv.WriteLine("frame,edge_pixels,off_edges,on_edges,off_elsewhere,on_elsewhere");
        for(var i=0;i<scores.Length;i++)
        {
            var s=scores[i];
            csv.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i},{s.Off.Edges},{s.Off.AtEdges:F4},{s.On.AtEdges:F4},{s.Off.Elsewhere:F4},{s.On.Elsewhere:F4}"));
        }
    }

    internal static int Run(string[] args)
    {
        if (args is not [var off,var on,var reference,var output]) { Console.Error.WriteLine("Usage: MsaaCheck score <off-folder> <on-folder> <larger-reference-folder> <new-output.csv>"); return 2; }
        try
        {
            var scores=Measure(off,on,reference); Write(output,scores);
            var closer=scores.Count(s=>s.On.AtEdges<s.Off.AtEdges);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,$"Spatial edge RMS {scores.Average(s=>s.Off.AtEdges):F3} -> {scores.Average(s=>s.On.AtEdges):F3} levels; elsewhere {scores.Average(s=>s.Off.Elsewhere):F3} -> {scores.Average(s=>s.On.Elsewhere):F3}; closer {closer}/{scores.Length}. Not temporal or GPU timing evidence."));
            return closer==scores.Length?0:1;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException) { Console.Error.WriteLine($"NOT_MEASURED: {e.Message}"); return 2; }
    }
}
