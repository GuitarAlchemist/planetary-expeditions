# Contributing to Planetary Expeditions

You don't need Claude or a particular editor to contribute. Start with the [current milestone](docs/first-milestone.md) and keep each change small enough to review on its own.

## How we work

1. **Product** names the outcome and acceptance criteria.
2. **Development** delivers an identifiable build and the commands to reproduce it.
3. **QA** independently runs the relevant [test cycle](docs/qa.md), including a meaningful failure case, and reports evidence and remaining risks.
4. **Product** accepts the experience or redirects the work. Record architecture decisions only when they constrain what comes next.

## Contribution checklist

- **Keep provenance with the data.** Record the source URL, product ID, coordinate convention, units, and credits. Distinguish measurements from reconstructed details such as rocks, dust, and lighting. Don't commit large source downloads or generated meshes; keep the instructions to reproduce them.
- **Make the check reproducible.** For behavior or data-contract changes, add a test that would have caught the problem. For visual changes, include a comparable preview and say what you checked by eye. For the scaffold, run `pwsh -NoProfile -File ./scripts/Test-Scaffold.ps1`.
- **Keep docs and checks in step.** Answer the four questions in [the QA plan's drift checklist](docs/qa.md#keep-docs-and-checks-from-drifting): source, test with a negative, walkthrough and verdict, docs in the same patch.
- **Review the diff before sharing.** Include the exact commands run, what passed, and what you didn't verify. Rider is one way to review a diff, not a requirement. Keep changes to Brutal in a separate discussion; don't copy its code into this repo by default.

[Matt Pocock's skills](https://github.com/mattpocock/skills) are an optional aid for working in small, tested steps. Install them in your own environment if you use them; this repo does not vendor them or depend on them.
