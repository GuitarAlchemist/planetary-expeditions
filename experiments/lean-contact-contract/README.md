# Exact contact visibility contract, Lean exploration

**Status: NO LEAN PROOF.** Native `lean`, `lake` and `elan` were absent
from PATH and the inspected user toolchain locations on 2026-12-24.
The read-only WSL distro listing itself returned `Wsl/E_ACCESSDENIED`.
No attempt was made to start, elevate, alter or install anything in the
WSL environment used by the ongoing Rattle build.

This is a small executable mathematical specification to prepare the Lean
proof. It is independent of the Vulkan shader source and does not claim
that the GPU obeys it. It uses integer numerators over a common denominator,
not floating point or a simulated image.

## Mathematical contract

Write raster visibility as r in [0,1]. For a valid, eligible primary
receiver and hit, with positive forward depth d < 20 m:

    visibility(r,d,hit) = min(r, smoothstep(15 m,20 m,d)).

For a miss, ineligible receiver, invalid/beyond-cutoff depth, or absent
direct light, retain r unchanged. In this abstraction eligibility includes
positive solar elevation and the supported receiver/AS path. It is an input,
not something the model proves.

Exact rational grid: depth d in integer millimetres; t = clamp(d-15000,0,5000),
L = 5000 (fade span), D = L³ = 125000000000. Then

    F(t) = t²(3L - 2t)
    fade(t) = F(t)/D
    numerator = min(rasterNumerator, F(t))

The model requires a raster numerator in [0,D]. The shader uses a floating
point smoothstep, actual interpolated depth, and actual Vulkan ray-query
results. **The rational grid is a specification abstraction, not a claim
of bit-exact equivalence.** It cannot prove GPU traversal, material quality,
ray origins, AS lifetime, true finite-Sun penumbrae or visual realism.

## Proposed Lean kernel proof split

Start with an integer/rational mathematical contract using core Lean,
without Mathlib, before considering floating-point refinement. The theorem
statements below are language-independent obligations, **not compiled Lean**.

1. For any integer t with 0 ≤ t ≤ L and L > 0,
   0 ≤ F(t) ≤ L³. Use t² ≥ 0, 3L−2t ≥ L, and
   the exact identity L³−F(t) = (L−t)²(L+2t) ≥ 0.
2. For 0 ≤ a ≤ b ≤ L, F(a) ≤ F(b). Factor:
   F(b)−F(a) = (b−a)[3L(a+b)−2(a²+ab+b²)].
   Establish a² ≤ La, b² ≤ Lb, and 2ab ≤ L(a+b),
   which yields nonnegative bracket. Extend through the clamped endpoints.
3. For 0 ≤ r ≤ D and eligible hit, min(r,F(t)) lies in [0,r].
   For miss/ineligible/out-of-range, result equals r.
4. Fix r, eligible=true, hit=true, and **positive** depth. The visibility
   result is nondecreasing with increasing depth (fade removes the contact
   effect). Do not assert monotonicity across d=0: invalid depths retain r,
   so that extension would be false.
5. Mutation control: replacing min with max invalidates the never-brightens
   theorem; take r = D/4, t = L/2 (max = D/2 > r). Treating a miss as
   full light invalidates identity at r=0. Always-dark hit invalidates
   the fade/combination specification.

Once a Lean executable is available, implement these obligations in one
small module using the ordinary standard-library integer lemmas. Require
kernel checking and inspect `#print axioms` for theorems; no `sorry`, added
axiom or unproved admitted theorem. A deliberately changed theorem/model
must fail. The above algebra is a proof plan, not a verified certificate.

## Executable tests (independent, no network)

```powershell
cd experiments/lean-contact-contract
$env:GOPROXY='off'
$env:GOSUMDB='off'
go test -count=1 -v ./...
```

Observed Go 1.27.1, exit 0: 5,001 exact fade numerator samples checked
against the complementary factorization, eight representative raster
levels over 21,000 positive depth samples each, 352 branch/boundary
cases, invalid raster rejection, and all three intentional mutants detected.
Examples from actual test output:

- max vs min: r=1, d=1 mm, eligible hit, got 1 instead of 0;
- miss full light: r=0, negative depth, ineligible miss, got D instead of 0;
- always dark: r=1, d=15001 mm, eligible hit, got 0 instead of 1.

Finite tests are useful witnesses, not universal Lean theorems. No code
imports this experiment; no app, shader, GPU, or Rattle change.
