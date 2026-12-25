# Scene reload experiment

This console-only C# experiment checks the proposed reload behavior: valid changes replace lighting data, bad or partial saves preserve the last valid scene, and camera state stays independent. It does not render terrain or integrate with Colossus.

Run from the repository root:

```powershell
dotnet run --project experiments/scene-reload/SceneReload.csproj
```

Schema 1 holds the sun and the marker. Schema 2 is opt-in and adds `RockToneGain`, a linear multiplier from 0.5 to 1.5 for the [rock material](../jezero-pilot/ROCK-LOOK-PROTOTYPE.md); without it the gain is 1:

```json
{ "Schema": 2, "Sun": { "Azimuth": 85, "Elevation": 25 }, "Marker": { "East": 0, "North": 0 }, "RockToneGain": 1.2 }
```

Schema 2 refuses the whole file if a name is unknown, repeated or missing, so a typo can't half apply. Schema 1 still skips unknown names.

The project uses .NET 11 and no external packages. It targets .NET 11 to try a native C# 15 union for the reload outcome: `Applied(revision)`, `Rejected(reason)`, or `Unchanged`.
