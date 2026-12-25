# Sol4 neutral control: diagnostic PASS, promotion HOLD

The prior close-view FAIL remains a FAIL (receipt 41ca70919a7d3063e55bf0ac7301e64a882e3f4db16f00c9c9ca0734188918b8). Compare the stock shader, the inserted tint code with all factors exactly one, and the same inserted code with empirical factors. They are separately compiled binaries; this is not yet a same-binary test. All inputs (executable, original shader, terrain, textures) match the prior receipts. Seven actual Vulkan captures per view, 14 total. Prior A/B images reproduced exactly; neutral and tinted replays also exact. Stock and tinted mask classifications identical in both poses.

| Pose | Stock to neutral | Stock to tinted | Neutral to tinted | Outside mask, neutral to tinted |
|---|---:|---:|---:|---:|
| Original receiver | 1 | 1 | 0 | 0 |
| Targeted slab | 0 | 20573 | 20573 | 0 |

Counts are changed pixels. The receiver's one red-channel LSB at x=216,y=453 (138 to 139, G/B unchanged) appears identically with neutral and empirical factors. Thus the change is associated with introducing the shader variant, not the empirical factor values at this pose. The precise compiler/driver cause is not established. No threshold is relaxed. The targeted pose retains its earlier strict PASS; the original strict stock-vs-candidate gate remains FAIL. The mask is a shader predicate, not an independent object-ID buffer.

Receipts: `artifacts/mastcamz-sol4-neutral-diagnostic/receipt.json` SHA256 e038686cf03f43f5a827655b6154175582eb6b3d336ab14fdffa395774702bd8; `artifacts/mastcamz-sol4-neutral-target/receipt.json` SHA256 13a0c8857daafcb1c42be49ffff4bc8bea31697bc9259cfcb3cd6a5a939b96d1. Reproduce using `proto-sol4-neutral-diagnostic.py` with the corresponding prior capture directory; add `--pose targeted-rock-group` for the latter. Existing experimental runtime is copied; no production source modifications.

Next: stable per-piece identity and a single shader binary with data-driven neutral/empirical parameters; then inspect actual grain and dust-coating improvements, motion and timings. Do not promote this tint as measured intrinsic albedo.
