# Bundler ADR-0001 — Optional SBP and explicit compatibility boundaries

**Status:** Accepted product boundaries and candidate technical route; implementation and acceptance remain pending.

Bundler will offer Unity Scriptable Build Pipeline as an optional Editor build path, alongside the existing Builtin and Simulation pipelines. Existing users must compile and use those pipelines without installing SBP. Selecting unavailable SBP must fail clearly; it must never silently fall back to Builtin. This delivery does not change Client build selection or add runtime SBP dependencies.

Compatibility means preserving Bundler's public build/loading contract, rules, naming, dependency closure, manifest format and supported option effects. It does not require byte-identical Builtin/SBP archives or identical raw Unity asset enumeration. Any alias-induced differences in raw `GetAllAssetNames`/`LoadAllAssets` must be documented rather than presented as identical behavior.

## Deliberate option policies

- DryRun may serialize and clean temporary raw data, but must not archive or publish final AssetBundles. Bundler's existing JSON manifest phase remains part of DryRun.
- `IgnoreTypeTreeChanges` must not suppress a necessary SBP rebuild after a serialized-layout change. Ordinary unchanged-input cache reuse and `ForceRebuildAssetBundle` remain separate concerns.
- Selecting SBP with `StripUnatlasedSpriteCopies` must fail explicitly before build work/output publication in this delivery; do not silently ignore it or implement an unverified approximation.
- Other existing features/options remain acceptance obligations. Unsupported or unverified mappings do not become supported merely because a build returns success.

## Interface and optional-dependency route

Keep `IPipeline.Build(rules, settings)` and the existing factory-selection model. Add the correctly spelled `BundleGenerator.ScriptablePipeline` while retaining `ScriptalbePipeline` as a forwarding compatibility alias without a new automatic deprecation warning. Do not add a redundant backend selector to settings.

The first isolation candidate is one separate optional SBP Editor assembly, with no mandatory SBP reference in the always-active base Editor assembly. Fresh-project import/compilation without and with SBP is the first mechanism gate; `versionDefines` alone is insufficient. If that gate fails, return to the owner before changing packaging or consumer configuration. No new public test-only interface is required.

## Consequences

Pin the initial matrix to SBP 1.20.1 on Unity 2019.4.40f1 and 2022.3.62f3, Windows x64. Validate through the existing public build interface and real IBundler loading/lifecycle, plus relevant Player verification and both package-presence states. Do not infer support for every older patch or later SBP release, or raise the existing non-SBP minimum. Installing an editor remains a separate authorization. No speedup threshold is promised.

Early isolated probes are preliminary evidence, not an acceptance certificate. In particular, the remaining-options probe did not establish type-tree/cache behavior or StrictMode parity. These policies were approved by the user; they do not depend on that probe's invalid experimental rationale. Keep failed/inconclusive results visible and replace them with valid tests before accepting the feature.

Source: user decisions Q1–Q16 for [Bundler issue #6](https://github.com/VyronLee/vFrame.Bundler/issues/6); approved [workspace specification #109](https://github.com/VyronLee/vFrame.AIWorkspace/issues/109), with child tickets #110–#117; workspace evidence audit `docs/audit/2026-10-18-bundler-sbp-evidence.md`.
