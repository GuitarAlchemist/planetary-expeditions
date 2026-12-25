using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;

// A local proposal, never a measured image result. Only the app's existing schema 2 is emitted.
internal sealed record SceneVariant(string Ref, string Sha256, string ContentBase64, double Gain)
{
    public static SceneVariant From(string reference, byte[] bytes, double gain) =>
        new(reference, Convert.ToHexStringLower(SHA256.HashData(bytes)), Convert.ToBase64String(bytes), gain);
}

internal sealed record SurveyVariantPlan(
    string Schema, string Axis, SceneVariant Retain, SceneVariant[] Candidates, string PoseReplayKey,
    string Decision, string Rollback, string Diagnosis, string RequiredRendererFlag,
    string Scope, string RenderState)
{
    public static SurveyVariantPlan Prepare(byte[] baseline, string poseReplayKey)
    {
        if (poseReplayKey.Length != 64 || !poseReplayKey.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new InvalidDataException("Invalid survey replay key.");
        // Real loader, exclusively on a scratch file. No input scene ever written here.
        var scratch = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(scratch, baseline);
            var loader = new SceneReloader(scratch);
            if (loader.CheckForChangesAsync().GetAwaiter().GetResult() is not Applied(1)
                || loader.ActiveScene is not { Schema: 2, RockToneGain: 1, Sun: { } sun, Marker: { } marker } original)
                throw new InvalidDataException("Survey needs a valid neutral schema-2 baseline.");
            var candidates = new List<SceneVariant>();
            var revision = 1;
            foreach (var (id, gain) in new[] { ("dark", .85), ("light", 1.15) })
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new RockToneScene(2, sun, marker, gain));
                File.WriteAllBytes(scratch, bytes);
                if (loader.CheckForChangesAsync().GetAwaiter().GetResult() is not Applied(var applied)
                    || applied != ++revision || loader.ActiveScene != original with { RockToneGain = gain })
                    throw new InvalidDataException("The variant changed more than its gain.");
                candidates.Add(SceneVariant.From($"scene/{id}.json", bytes, gain));

                // Independently revert each candidate to the exact baseline bytes.
                File.WriteAllBytes(scratch, baseline);
                if (loader.CheckForChangesAsync().GetAwaiter().GetResult() is not Applied(var reverted)
                    || reverted != ++revision || loader.ActiveScene != original || !File.ReadAllBytes(scratch).SequenceEqual(baseline))
                    throw new InvalidDataException("The baseline did not restore exactly.");
            }
            return new("planetary-survey-rock-tone-plan/1", "RockToneGain", SceneVariant.From("scene/baseline.json", baseline, 1),
                [.. candidates], poseReplayKey, "HOLD", "SCRATCH_VERIFIED_ONLY", "NOT_MEASURED", "PLANETARY_ROCK_LOOK=1",
                "Procedural rock material only; observed Sol 3 not ground-truth colour for this knob.",
                "NOT_MEASURED");
        }
        finally { File.Delete(scratch); } // only the unique OS-created scratch file
    }

    public static void SelfTest()
    {
        var baseline = "{ \"Schema\": 2, \"Sun\": { \"Azimuth\": 85, \"Elevation\": 25 }, \"Marker\": { \"East\": 0, \"North\": 0 } }\n"u8.ToArray();
        var key = new string('a', 64);
        var a = Prepare(baseline, key);
        var b = Prepare(baseline, key);
        void Require(bool pass, string name)
        {
            if (!pass) throw new InvalidDataException("Failed: " + name);
            Console.WriteLine("PASS " + name);
        }
        Require(JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b), "tone plan byte replay");
        Require(a.Candidates.Select(v => v.Gain).SequenceEqual([.85, 1.15]) && a.Candidates.Select(v => v.Sha256).Append(a.Retain.Sha256).Distinct().Count() == 3,
            "two distinct bounded tone variants");
        Require(Convert.FromBase64String(a.Retain.ContentBase64).SequenceEqual(baseline) && a.Rollback == "SCRATCH_VERIFIED_ONLY", "exact baseline saved and scratch rollback");
        Require(a.Decision == "HOLD" && a.Diagnosis == "NOT_MEASURED" && a.RenderState == "NOT_MEASURED", "no promotion before measured frames");
        Require(a.PoseReplayKey == key, "plan pinned to CPU pose stream");
        void Reject(byte[] bytes, string poseKey, string label)
        {
            try { _ = Prepare(bytes, poseKey); }
            catch (InvalidDataException) { Require(true, label); return; }
            throw new InvalidDataException("Accepted: " + label);
        }
        Reject("{\"Schema\":1,\"Sun\":{\"Azimuth\":85,\"Elevation\":25},\"Marker\":{\"East\":0,\"North\":0}}"u8.ToArray(), key, "legacy baseline not sufficient");
        Reject("{\"Schema\":2,\"Sun\":{\"Azimuth\":85,\"Elevation\":25},\"Marker\":{\"East\":0,\"North\":0},\"RockToneGain\":1.1}"u8.ToArray(), key, "cannot replace a non-neutral baseline silently");
        Reject("{\"Schema\":2,\"Sun\":{\"Azimuth\":85,\"Elevation\":25},\"Marker\":{\"East\":0,\"North\":0},\"Camera\":1}"u8.ToArray(), key, "reject unexpected camera state");
        Reject(baseline, "bad", "invalid replay key");
    }
}
