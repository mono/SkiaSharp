# Issue Triage Report — #4599

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-19T04:30:00Z |
| Type | type/bug (0.98 (98%)) |
| Area | area/SkiaSharp (0.72 (72%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** On Azure DevOps x64 Mac Catalyst agents, the Metal device reports neither the Apple7+ nor Mac2 GPU family accepted by the Ganesh and Graphite test renderers, so both backends are opted out and cannot be required.

**Analysis:** The test renderers directly P/Invoke Metal and reject a device unless supportsFamily: reports Apple7+, Apple8, Apple9, or Mac2. The Mac Catalyst CI configuration documents that Catalyst exposes iOS-style families rather than Mac2, while the x64 virtualized driver may also omit Apple7+, so both Ganesh and Graphite fail their preflight and remain skipped. The likely fix is to verify the family requirements on a real Apple Silicon Catalyst host and then adjust the probe or infrastructure/golden coverage without weakening the required-backend policy on unsupported virtualized agents.

**Recommendations:** **needs-investigation** — The failure and current opt-out are confirmed in source, but the correct fix depends on behavior of a real Apple Silicon Mac Catalyst Metal device.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | os/macOS |
| Backends | backend/Metal |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug, os/macOS, backend/Metal, area/Tests |

## Evidence

### Reproduction

1. Run the Mac Catalyst test leg on an Azure DevOps hosted x64 macOS agent.
2. Create the system default Metal device in the Ganesh or Graphite renderer.
3. Probe supportsFamily: for Apple9, Apple8, Apple7, and Mac2.
4. Observe that no accepted family is reported and both Metal backends are opted out in CI.

**Environment:** Azure DevOps dnceng-public mono-SkiaSharp Mac Catalyst CI, hosted x64 macOS agent; SkiaSharp nightly/CI.

**Related issues:** #4555, #4598, #4591, #4575

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4555 — iOS simulator Graphite Metal pipeline failure; related Metal opt-out with a different cause.
- https://github.com/mono/SkiaSharp/issues/4598 — macOS virtualized Metal shutdown hang; related Metal opt-out with a different cause.
- https://github.com/mono/SkiaSharp/issues/4591 — Umbrella issue tracking re-enabling opted-out GPU backends.
- https://github.com/mono/SkiaSharp/issues/4575 — GPU test policy requiring declared opt-outs.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | platform-specific |
| Error message | MTLDevice does not support any MTLGPUFamily that Ganesh needs (Apple7+, Mac2); MTLDevice does not support a Skia-Graphite MTLGPUFamily (Apple7+, Mac2). |
| Repro quality | complete |
| Target frameworks | Mac Catalyst |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | Nightly / CI |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current renderer probes and Mac Catalyst CI opt-out still contain the reported family assumptions and the issue remains open. |

## Analysis

### Technical Summary

The test renderers directly P/Invoke Metal and reject a device unless supportsFamily: reports Apple7+, Apple8, Apple9, or Mac2. The Mac Catalyst CI configuration documents that Catalyst exposes iOS-style families rather than Mac2, while the x64 virtualized driver may also omit Apple7+, so both Ganesh and Graphite fail their preflight and remain skipped. The likely fix is to verify the family requirements on a real Apple Silicon Catalyst host and then adjust the probe or infrastructure/golden coverage without weakening the required-backend policy on unsupported virtualized agents.

### Rationale

This is a real platform-specific test failure rather than a consumer API issue: the issue supplies exact exceptions, CI scope, and the affected backend opt-out, and the source confirms both renderers implement the family gate. area/SkiaSharp is the closest valid taxonomy label because the repository taxonomy has no area/Tests label; the affected code is the shared SkiaSharp test harness. Severity is medium because the backends cannot be gated on this CI leg, but production rendering is not shown to fail and an explicit opt-out currently prevents a crash or hang.

### Key Signals

- "A Mac Catalyst app sees iOS-style Metal GPU families, never Mac2" — **issue body** (Catalyst's family namespace differs from the macOS assumption in the probe.)
- "The device is created, but reports none of the GPU families Skia requires" — **issue body** (This is a capability/probe mismatch, not device creation or shader compilation failure.)
- "MetalHasRenderCapableFamily checks Apple9, Apple8, Apple7, and Mac2" — **tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs:79-95** (Ganesh intentionally throws before command-queue creation when the device fails the accepted-family test.)
- "MetalCanDriveGraphite returns MetalHasGraphiteCapableFamily() || IsRunningOnAppleSimulator" — **tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs:97-121** (Graphite has a simulator exception but no Mac Catalyst-specific family handling.)
- "SKIASHARP_TEST_SKIP_GPU: ganesh-metal,graphite-metal" — **scripts/azure-templates-stages-tests.yml:174-180** (The Mac Catalyst leg currently declares both backends unavailable rather than exercising them.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs` | 38-55 | direct | Ganesh creates the system Metal device, calls MetalHasRenderCapableFamily, and throws the reported InvalidOperationException before allocating a command queue when no accepted family is found. |
| `tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs` | 79-95 | direct | The family probe only tests Metal family values Apple7, Apple8, Apple9, and Mac2. |
| `tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs` | 29-47 | direct | Graphite performs the same pre-command-queue capability gate and throws the reported Graphite-specific exception when it fails. |
| `tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs` | 97-121 | direct | Graphite whitelists Apple simulator environment variables but has no Mac Catalyst-specific fallback; otherwise it requires Apple7+ or Mac2. |
| `scripts/azure-templates-stages-tests.yml` | 167-180 | direct | The Mac Catalyst job explicitly opts out of both Metal backends and records issue #4599 as the reason. |
| `tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs` | 42-47 | related | GpuPolicy marks both Metal backends as required on Apple platforms, so the CI opt-out is the declared agent exception rather than the normal policy. |

### Workarounds

- Keep the explicit Mac Catalyst opt-out on the current x64 virtualized agent until a real Apple Silicon Catalyst device verifies the family probe and rendering path.
- Use the raster backend for Mac Catalyst CI coverage while Metal remains unavailable on this agent.

### Next Questions

- On a real Apple Silicon Mac Catalyst host, which MTLGPUFamily values does MTLDevice.supportsFamily: report?
- Does the Catalyst device satisfy Skia's actual Metal requirements despite not reporting Mac2, or does Skia reject it for a deeper capability reason?
- Can Graphite Mac Catalyst goldens be harvested and can the existing Ganesh Catalyst goldens render successfully on Apple Silicon?

### Resolution Proposals

**Hypothesis:** The preflight family probe applies macOS-family assumptions to Mac Catalyst and the current x64 virtualized driver lacks a family that Skia accepts; a real Apple Silicon Catalyst check is needed before changing the probe.

1. **Verify and adapt Catalyst Metal capability probing** — investigation, confidence 0.88 (88%), cost/m, validated=untested
   - Run both renderers on a real Apple Silicon Mac Catalyst host, compare the reported families and Skia bring-up behavior, then add a narrowly scoped Catalyst capability rule only if the device is demonstrably compatible. Preserve the opt-out for unsupported virtualized agents.
2. **Enable Catalyst Metal coverage on a capable Apple Silicon agent** — fix, confidence 0.78 (78%), cost/l, validated=untested
   - After capability verification, move Mac Catalyst GPU tests to an Apple Silicon agent, remove the opt-out for that leg, and harvest the missing Graphite Mac Catalyst goldens while retaining a separate skip for virtualized x64 agents.

**Recommended proposal:** Verify and adapt Catalyst Metal capability probing

**Why:** The issue explicitly distinguishes Catalyst family reporting from the x64 virtualized-driver limitation, so hardware verification must precede any probe relaxation or CI re-enablement.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The failure and current opt-out are confirmed in source, but the correct fix depends on behavior of a real Apple Silicon Mac Catalyst Metal device. |
| Suggested repro platform | macos |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the classified bug, SkiaSharp, macOS, Metal, compatibility, reliability, and triaged labels. | labels=type/bug, area/SkiaSharp, os/macOS, backend/Metal, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.91 (91%) | Cross-reference the related Metal and GPU-policy issues identified in the report. | linkedIssue=#4598 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4599,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-19T04:30:00Z",
    "currentLabels": [
      "type/bug",
      "os/macOS",
      "backend/Metal",
      "area/Tests"
    ]
  },
  "summary": "On Azure DevOps x64 Mac Catalyst agents, the Metal device reports neither the Apple7+ nor Mac2 GPU family accepted by the Ganesh and Graphite test renderers, so both backends are opted out and cannot be required.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.72
    },
    "platforms": [
      "os/macOS"
    ],
    "backends": [
      "backend/Metal"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "platform-specific",
      "errorMessage": "MTLDevice does not support any MTLGPUFamily that Ganesh needs (Apple7+, Mac2); MTLDevice does not support a Skia-Graphite MTLGPUFamily (Apple7+, Mac2).",
      "reproQuality": "complete",
      "targetFrameworks": [
        "Mac Catalyst"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run the Mac Catalyst test leg on an Azure DevOps hosted x64 macOS agent.",
        "Create the system default Metal device in the Ganesh or Graphite renderer.",
        "Probe supportsFamily: for Apple9, Apple8, Apple7, and Mac2.",
        "Observe that no accepted family is reported and both Metal backends are opted out in CI."
      ],
      "environmentDetails": "Azure DevOps dnceng-public mono-SkiaSharp Mac Catalyst CI, hosted x64 macOS agent; SkiaSharp nightly/CI.",
      "relatedIssues": [
        4555,
        4598,
        4591,
        4575
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4555",
          "description": "iOS simulator Graphite Metal pipeline failure; related Metal opt-out with a different cause."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4598",
          "description": "macOS virtualized Metal shutdown hang; related Metal opt-out with a different cause."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4591",
          "description": "Umbrella issue tracking re-enabling opted-out GPU backends."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4575",
          "description": "GPU test policy requiring declared opt-outs."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "Nightly / CI"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current renderer probes and Mac Catalyst CI opt-out still contain the reported family assumptions and the issue remains open."
    }
  },
  "analysis": {
    "summary": "The test renderers directly P/Invoke Metal and reject a device unless supportsFamily: reports Apple7+, Apple8, Apple9, or Mac2. The Mac Catalyst CI configuration documents that Catalyst exposes iOS-style families rather than Mac2, while the x64 virtualized driver may also omit Apple7+, so both Ganesh and Graphite fail their preflight and remain skipped. The likely fix is to verify the family requirements on a real Apple Silicon Catalyst host and then adjust the probe or infrastructure/golden coverage without weakening the required-backend policy on unsupported virtualized agents.",
    "rationale": "This is a real platform-specific test failure rather than a consumer API issue: the issue supplies exact exceptions, CI scope, and the affected backend opt-out, and the source confirms both renderers implement the family gate. area/SkiaSharp is the closest valid taxonomy label because the repository taxonomy has no area/Tests label; the affected code is the shared SkiaSharp test harness. Severity is medium because the backends cannot be gated on this CI leg, but production rendering is not shown to fail and an explicit opt-out currently prevents a crash or hang.",
    "keySignals": [
      {
        "text": "A Mac Catalyst app sees iOS-style Metal GPU families, never Mac2",
        "source": "issue body",
        "interpretation": "Catalyst's family namespace differs from the macOS assumption in the probe."
      },
      {
        "text": "The device is created, but reports none of the GPU families Skia requires",
        "source": "issue body",
        "interpretation": "This is a capability/probe mismatch, not device creation or shader compilation failure."
      },
      {
        "text": "MetalHasRenderCapableFamily checks Apple9, Apple8, Apple7, and Mac2",
        "source": "tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs:79-95",
        "interpretation": "Ganesh intentionally throws before command-queue creation when the device fails the accepted-family test."
      },
      {
        "text": "MetalCanDriveGraphite returns MetalHasGraphiteCapableFamily() || IsRunningOnAppleSimulator",
        "source": "tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs:97-121",
        "interpretation": "Graphite has a simulator exception but no Mac Catalyst-specific family handling."
      },
      {
        "text": "SKIASHARP_TEST_SKIP_GPU: ganesh-metal,graphite-metal",
        "source": "scripts/azure-templates-stages-tests.yml:174-180",
        "interpretation": "The Mac Catalyst leg currently declares both backends unavailable rather than exercising them."
      }
    ],
    "codeInvestigation": [
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs",
        "lines": "38-55",
        "finding": "Ganesh creates the system Metal device, calls MetalHasRenderCapableFamily, and throws the reported InvalidOperationException before allocating a command queue when no accepted family is found.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs",
        "lines": "79-95",
        "finding": "The family probe only tests Metal family values Apple7, Apple8, Apple9, and Mac2.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs",
        "lines": "29-47",
        "finding": "Graphite performs the same pre-command-queue capability gate and throws the reported Graphite-specific exception when it fails.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs",
        "lines": "97-121",
        "finding": "Graphite whitelists Apple simulator environment variables but has no Mac Catalyst-specific fallback; otherwise it requires Apple7+ or Mac2.",
        "relevance": "direct"
      },
      {
        "file": "scripts/azure-templates-stages-tests.yml",
        "lines": "167-180",
        "finding": "The Mac Catalyst job explicitly opts out of both Metal backends and records issue #4599 as the reason.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs",
        "lines": "42-47",
        "finding": "GpuPolicy marks both Metal backends as required on Apple platforms, so the CI opt-out is the declared agent exception rather than the normal policy.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Keep the explicit Mac Catalyst opt-out on the current x64 virtualized agent until a real Apple Silicon Catalyst device verifies the family probe and rendering path.",
      "Use the raster backend for Mac Catalyst CI coverage while Metal remains unavailable on this agent."
    ],
    "nextQuestions": [
      "On a real Apple Silicon Mac Catalyst host, which MTLGPUFamily values does MTLDevice.supportsFamily: report?",
      "Does the Catalyst device satisfy Skia's actual Metal requirements despite not reporting Mac2, or does Skia reject it for a deeper capability reason?",
      "Can Graphite Mac Catalyst goldens be harvested and can the existing Ganesh Catalyst goldens render successfully on Apple Silicon?"
    ],
    "resolution": {
      "hypothesis": "The preflight family probe applies macOS-family assumptions to Mac Catalyst and the current x64 virtualized driver lacks a family that Skia accepts; a real Apple Silicon Catalyst check is needed before changing the probe.",
      "proposals": [
        {
          "title": "Verify and adapt Catalyst Metal capability probing",
          "description": "Run both renderers on a real Apple Silicon Mac Catalyst host, compare the reported families and Skia bring-up behavior, then add a narrowly scoped Catalyst capability rule only if the device is demonstrably compatible. Preserve the opt-out for unsupported virtualized agents.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Enable Catalyst Metal coverage on a capable Apple Silicon agent",
          "description": "After capability verification, move Mac Catalyst GPU tests to an Apple Silicon agent, remove the opt-out for that leg, and harvest the missing Graphite Mac Catalyst goldens while retaining a separate skip for virtualized x64 agents.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.78,
          "effort": "cost/l"
        }
      ],
      "recommendedProposal": "Verify and adapt Catalyst Metal capability probing",
      "recommendedReason": "The issue explicitly distinguishes Catalyst family reporting from the x64 virtualized-driver limitation, so hardware verification must precede any probe relaxation or CI re-enablement."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The failure and current opt-out are confirmed in source, but the correct fix depends on behavior of a real Apple Silicon Mac Catalyst Metal device.",
      "suggestedReproPlatform": "macos"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified bug, SkiaSharp, macOS, Metal, compatibility, reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "os/macOS",
          "backend/Metal",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Cross-reference the related Metal and GPU-policy issues identified in the report.",
        "risk": "low",
        "confidence": 0.91,
        "linkedIssue": 4598
      }
    ]
  }
}
```

</details>
