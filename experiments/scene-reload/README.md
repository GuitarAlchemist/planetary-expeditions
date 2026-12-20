# Scene reload experiment

This console-only C# experiment checks the proposed reload behavior: valid changes replace lighting data, bad or partial saves preserve the last valid scene, and camera state stays independent. It does not render terrain or integrate with Colossus.

Run from the repository root:

```powershell
dotnet run --project experiments/scene-reload/SceneReload.csproj
```

The project uses .NET 11 and no external packages. It targets .NET 11 to try a native C# 15 union for the reload outcome: `Applied(revision)`, `Rejected(reason)`, or `Unchanged`.
