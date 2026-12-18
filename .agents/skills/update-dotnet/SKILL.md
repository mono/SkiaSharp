---
name: update-dotnet
description: >
  Move SkiaSharp to a new .NET major: SDK and workload set, the TFMCurrent/TFMPrevious
  window, platform versions, Xcode/Android/Emscripten toolchains, Docker images,
  samples, tests, CI pipelines, workflows, skills and docs, then validate in public
  and internal CI.

  Use whenever the user asks to update, bump or move to a new .NET version or SDK,
  e.g. "/update-dotnet 12", "update to .NET 12", "move to the net12 SDK", "drop net10",
  "bump TFMCurrent", "test the .NET 12 preview", "what do we need for .NET 12", or asks
  which files still reference an old .NET version.

  Not for Skia milestone updates (use update-skia) or native dependency bumps
  (use native-dependency-update).
---

# Update .NET

Moves the supported .NET window forward one release. For `/update-dotnet 12` with
the repository on `net11.0`/`net10.0`:

| | Before | After |
|---|---|---|
| `TFMCurrent` | `net11.0` | `net12.0` |
| `TFMPrevious` | `net10.0` | `net11.0` |
| Dropped | — | `net10.0` |

[`references/guide.md`](references/guide.md) is the source of truth for **what**
changes and why, with snippets and the known failure modes. Read it fully before
editing; "the guide" below means that file. This skill adds the **how**: ordering,
the inventory script, decision checkpoints and the CI orchestration.

Read `source/SkiaSharp.Build.props` first to learn the current window. If the
requested major isn't `TFMCurrent + 1`, stop and explain. Skipping a major or going
backwards changes the support policy, so the maintainer needs to decide.

## Phase 1 — Research the inputs (no edits yet)

Fill in the inputs table from the guide's section 1 for the new major: SDK patch,
workload set, recommended Xcode, Apple and Android TPVs, minimum OS versions,
Emscripten, MAUI, ASP.NET Core, Uno, Tizen availability, Docker tags and base-OS
suffixes, and cross-build image tags.

- Install the SDK locally first and read real values from it. Guessing these
  values caused most of the .NET 11 rework.
  - Xcode: `RecommendedXcodeVersion` in `packs/Microsoft.iOS.Sdk.*/targets/Microsoft.iOS.Sdk.Versions.props`.
  - Emscripten: the `Microsoft.NET.Runtime.Emscripten.*` pack names.
  - Apple TPVs: the Apple SDK pack names.
- Check that the packages restore from the approved feeds (`dotnet-public`,
  `dotnet-eng`). Query
  `https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet-public/nuget/v3/flat2/<id>/index.json`
  for the workload packs, MAUI, ASP.NET Core and Uno versions you plan to use.
  List anything missing; the maintainer must request mirroring, because
  `nuget.org` is not allowed in CI.
- For a preview, confirm the maintainer wants `allowPrerelease: true` on `main`,
  rather than the side-by-side preview testing described in the guide.

**Checkpoint:** show the maintainer the filled-in table, the missing packages and
anything unavailable (no Tizen workload, no Xcode image, no stable Uno). Explain
the options and their trade-offs, then ask how to proceed. Typical decisions:
keep Tizen on the previous band, wait for a stable Uno, which macOS image to use.

## Phase 2 — Inventory

```bash
python3 .agents/skills/update-dotnet/scripts/find-dotnet-references.py <current> <previous>
```

For 12: `... find-dotnet-references.py 11 10`. Save the output in the session
workspace and use it as the work list. Classify each hit using the guide's
section 2: current → new, current → becomes previous, previous → drop, or
coincidence/history. The trailing **toolchain files** list has no version strings,
but every entry must still be reviewed.

## Phase 3 — Edit, in dependency order

Follow the guide's sections 3–7. Order matters, because later steps evaluate the
earlier ones:

1. `global.json`, `scripts/azure-templates-variables.yml`, `source/SkiaSharp.Build.props`
   (the window, TPVs, `MauiVersion`, minimum OS, `UsePreviewTFM`). Move the
   Arcade Maestro subscription to `.NET <new> Eng` (guide section 3).
2. Platforms: Apple pools and Xcode, Android legs and sdkmanager IDs, Tizen,
   the Emscripten mapping (all four targets files plus the native WASM matrix and
   merge lists), Blazor TFM order.
3. Hard-coded frameworks: test cake scripts, Integration tests, test projects,
   samples, utils, benchmarks, fuzzing, Docker images.
4. Dependencies: Uno, ASP.NET Core, API-diff reference packs in `VERSIONS.txt`.
5. Automation: GitHub workflows, skills (anything passing `-p:TargetFramework=`),
   `AGENTS.md`, `documentation/dev/*`.

Repository rules still apply. This is a C#/build-only change, so bootstrap with
`dotnet cake --target=externals-download`. Never edit `*.generated.cs`. Keep
public APIs unchanged; dropping a TFM and raising a minimum OS are
consumer-visible, so call them out in the PR description.

## Phase 4 — Validate locally

```bash
dotnet build binding/SkiaSharp/SkiaSharp.csproj
dotnet test tests/SkiaSharp.Tests.Console.slnx -p:TargetFramework=net<new>.0 -p:TargetFrameworks=net<new>.0
```

Also build at least one Apple and one Android sample or the device-test project
if the machine can. Workload validation errors (Xcode version, minimum OS,
runtime packs) show up here first. Check the guide's failure table before
debugging from scratch.

## Phase 5 — CI

A .NET bump touches every stage, so both pipelines must pass on the **final head**.

- **Public** (`dnceng-public/public`, definition 345) runs on the PR. If the
  `dotnet-SkiaSharp` check never appears, the pipeline's GitHub service connection
  may be broken. Tell the maintainer; it is not a code problem.
- **Internal** (`dnceng/internal`) has package (1642) and tests (1630). They
  only trigger on `main`/`release/*`, so queue them for the branch:

```bash
T=$(az account get-access-token --resource 499b84ac-1321-427f-aa17-267ca6975798 --query accessToken -o tsv)
SHA=$(git rev-parse HEAD); REF=refs/heads/<branch>
# 1. Mirror the branch (the internal repo is not updated from GitHub PR branches)
git -c http.extraheader="AUTHORIZATION: bearer $T" push \
  https://dev.azure.com/dnceng/internal/_git/dotnet-SkiaSharp $SHA:$REF
# 2. Package build; its completion triggers a tests run with the fresh packages
curl -s -X POST -H "Authorization: Bearer $T" -H 'Content-Type: application/json' \
  "https://dev.azure.com/dnceng/internal/_apis/pipelines/1642/runs?api-version=7.1" \
  -d "{\"resources\":{\"repositories\":{\"self\":{\"refName\":\"$REF\",\"version\":\"$SHA\"}}}}"
# 3. Optional, to check infrastructure early: tests on the new commit against an
#    older package build (pipeline resource version = that build's buildNumber)
curl -s -X POST -H "Authorization: Bearer $T" -H 'Content-Type: application/json' \
  "https://dev.azure.com/dnceng/internal/_apis/pipelines/1630/runs?api-version=7.1" \
  -d "{\"resources\":{\"repositories\":{\"self\":{\"refName\":\"$REF\",\"version\":\"$SHA\"}},\"pipelines\":{\"SkiaSharp\":{\"version\":\"<package buildNumber>\"}}}}"
```

- A package build takes several hours, with packaging and signing at the end.
  Queue a new one only after the final push. Cancel superseded package runs, or
  they trigger tests on stale code.
- For failures, read the job timeline issues, then the failing task's log. Agent
  loss ("We stopped hearing from agent") and disk-full errors are usually real
  resource problems caused by the bump, not flakiness. Compare the job's
  `Get the volume information` logs with a `main` run before blaming the agent.
- Some jobs may need one-time pool or resource authorization; only a maintainer
  can approve that.

## Phase 6 — Final sweep and hand-off

1. Re-run the inventory for the **old** current major:
   `find-dotnet-references.py <old current>`. Every remaining hit should be a
   deliberate "previous" reference or history.
2. Get an independent read-only review of `.github/workflows`, `.agents/skills`,
   scripts and Dockerfiles for stale versions. Last time, a skill script that
   forced the old TFM was only caught this way.
3. Update `references/guide.md` with anything new: new
   inputs, new toolchain files (also add them to `TOOLCHAIN_REVIEW` in the script)
   and new failure modes. The next update depends on this.
4. Open the PR with the repository template. Use the `pr-commit-message` skill
   for the squash message.

## Gotchas worth remembering

- Most churn comes from toolchains, not TFMs: Xcode images, simulator runtimes,
  Android packages, cross-image tools, agent disk/memory. Phase 1 exists to find
  these before CI does.
- Hosted Azure DevOps macOS images lag behind new Xcode releases; follow
  dotnet/maui's pool choice.
- When a hosted agent dies mid-build, look for unexpected rebuilds or relinks in
  the binlog, not just the hardware.
- Dropped TFMs and raised OS minimums are breaking for consumers on old
  platforms. They are expected with a .NET bump, but must be listed in the PR.
