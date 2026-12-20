# Planetary Expeditions

Explore real planetary landscapes and robotic missions. The first expedition is **Mars Expedition: Jezero**, a future orbit-to-ground scene around Perseverance's historical landing site.

`scenes/mars/jezero/scene.json` records the [NASA landing reference](https://psg.gsfc.nasa.gov/apps/mars/), the [NASA mission map](https://science.nasa.gov/mission/mars-2020-perseverance/location-map/), and a [candidate HiRISE terrain product](https://www.uahirise.org/dtm/ESP_048842_1985) (NASA/JPL-Caltech/UArizona). Terrain coverage at the anchor is not yet verified. This repository contains no imagery, rover model, imported Brutal source, or renderer today.

## Validate the scaffold

```powershell
pwsh -NoProfile -File ./scripts/Test-Scaffold.ps1
```

For a fresh copy of the project skeleton, run `pwsh -NoProfile -File ./scripts/New-ExpeditionScaffold.ps1 -Destination <new-directory>`. It refuses to overwrite a differing file.

Read the [contribution guide](CONTRIBUTING.md) for how we work.

See [the first milestone](docs/first-milestone.md) and [the Claude Code kickoff](docs/claude-kickoff.md).
