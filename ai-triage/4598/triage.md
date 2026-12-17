# Issue Triage Report — #4598

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-20T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/Build (0.88 (88%)) |
| Suggested action | needs-investigation (0.95 (95%)) |

**Issue Summary:** The x64 Azure DevOps macOS test leg can hang for the full 180-minute timeout after virtualized Metal device and command-queue initialization, publishing no test results or TRX artifacts.

**Analysis:** The macOS x64 CI pool exposes virtualized Metal whose command-queue creation can leave dispatch state that prevents the test host from exiting. The pipeline currently avoids the hang by declaring ganesh-metal and graphite-metal in SKIASHARP_TEST_SKIP_GPU, but that removes Metal coverage and does not establish whether the behavior is a SkiaSharp defect or an Apple/virtual-driver limitation. The likely durable path is an Apple Silicon macOS pool, supplemented by a minimal device-plus-command-queue repro to isolate the driver behavior.

**Recommendations:** **needs-investigation** — The current repository confirms the explicit workaround but not a durable fix; infrastructure validation and a minimal driver repro are needed before changing the opt-out.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/Build |
| Platforms | os/macOS |
| Backends | backend/Metal |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug, os/macOS, backend/Metal, area/Tests |

## Evidence

### Reproduction

1. Run the tests-netcore macOS job on the Azure DevOps hosted x64 pool.
2. Allow Ganesh Metal or Graphite Metal initialization to call MTLCreateSystemDefaultDevice and create a command queue on the virtualized Metal driver.
3. Observe that the test host does not complete shutdown, the job reaches the 180-minute timeout, and no TRX files are available for publication.

**Environment:** Azure DevOps dnceng-public mono-SkiaSharp macOS hosted agent, x64 architecture, nightly/CI SkiaSharp, net10.0.

**Related issues:** #4555, #4575, #4591, #4599

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4555 — Related iOS simulator Graphite Metal limitation.
- https://github.com/mono/SkiaSharp/issues/4591 — Tracking issue for re-enabling currently opted-out GPU backends.
- https://github.com/mono/SkiaSharp/issues/4599 — Related Mac Catalyst Metal GPU-family limitation.
- https://github.com/mono/SkiaSharp/pull/4575 — Change that made GPU backends required and replaced runtime skips with declared CI opt-outs.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | platform-specific |
| Error message | The macOS test host hangs during shutdown until the 180-minute job timeout; no TRX files are published. |
| Repro quality | partial |
| Target frameworks | net10.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | Nightly / CI |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current YAML still opts Ganesh Metal and Graphite Metal out on the macOS leg, and the current renderer code still performs the Metal bring-up path described by the report. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.91 (91%) |
| Reason | The issue attributes the hang to removing the prior runtime x64 Azure DevOps guard in PR #4575; the current code now relies on a CI opt-out, so the failure is a regression in test-leg behavior after GPU tests became required. |
| Worked in version | Before PR #4575 |
| Broke in version | After PR #4575 |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.97 (97%) |
| Reason | The current test pipeline retains the exact macOS Metal opt-out and no Apple Silicon migration or native minimal repro fix is present in the inspected repository files. |
| Related PRs | — |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The macOS x64 CI pool exposes virtualized Metal whose command-queue creation can leave dispatch state that prevents the test host from exiting. The pipeline currently avoids the hang by declaring ganesh-metal and graphite-metal in SKIASHARP_TEST_SKIP_GPU, but that removes Metal coverage and does not establish whether the behavior is a SkiaSharp defect or an Apple/virtual-driver limitation. The likely durable path is an Apple Silicon macOS pool, supplemented by a minimal device-plus-command-queue repro to isolate the driver behavior.

### Rationale

This is a reproducible CI reliability failure with severe loss of test-leg coverage, not an ordinary rendering assertion. The affected code and YAML are in the test/CI surface, so area/Build is the closest supported taxonomy value; macOS and Metal are explicit. The report claims a regression after #4575, while current source evidence shows the workaround remains active and the underlying infrastructure limitation is unresolved.

### Key Signals

- "The job ran 168 minutes with no output and was killed at the 180-minute timeout; no TRX files were found." — **issue body** (A hung host hides all results from the leg and makes unrelated regressions invisible.)
- "Merely calling MTLCreateSystemDefaultDevice + newCommandQueue on the x64 virtualized driver leaves state that never signals." — **issue body** (The failure boundary is Metal driver initialization/shutdown, before meaningful Skia rendering.)
- "scripts/azure-templates-stages-tests.yml declares SKIASHARP_TEST_SKIP_GPU: ganesh-metal,graphite-metal for tests_netcore_macos." — **code investigation** (The repository acknowledges and currently mitigates the limitation, but at the cost of Metal coverage.)
- "Both renderers probe Metal GPU families before allocating a command queue." — **code investigation** (Current code already avoids queue creation when the device lacks a supported family, but a device that passes the probe can still expose the reported shutdown hazard.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `scripts/azure-templates-stages-tests.yml` | 94-105 | direct | The tests_netcore_macos job runs on the configured macOS pool and explicitly sets SKIASHARP_TEST_SKIP_GPU to ganesh-metal,graphite-metal, with an inline explanation that the x64 virtualized driver can hang host shutdown after Metal command-queue creation. |
| `tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs` | 22-58 | direct | Ganesh Metal creates the system device, checks for a supported GPU family, then calls newCommandQueue and performs rendering; queue and device are released in finally. The queue creation is therefore a direct candidate for the reported shutdown interaction. |
| `tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs` | 22-66 | direct | Graphite Metal follows the same device-family probe and newCommandQueue sequence, then creates the Graphite context and submits work; it independently shares the reported initialization path. |
| `tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs` | 35-61 | related | Metal backends are required on Apple platforms unless disabled by the per-agent opt-out, so removing the YAML declaration without fixing the pool would turn the hang/bring-up limitation into a failing required backend. |
| `documentation/dev/gpu-test-policy.md` | 7-25, 55-72 | context | The documented policy treats explicit per-agent opt-outs as the supported mechanism for environment limitations and requires them to be removed when the agent gains capability. |

**Error fingerprint:** `macos-x64-virtualized-metal-command-queue-shutdown-hang`

### Workarounds

- Keep ganesh-metal and graphite-metal explicitly listed in SKIASHARP_TEST_SKIP_GPU on the x64 macOS pool so the test host does not enter the known virtualized-Metal path.
- Run the macOS Metal leg on an Apple Silicon agent with real Metal hardware instead of the x64 virtualized pool.
- Create a native minimal repro that only creates the default Metal device and command queue, then exits, to determine whether the shutdown hang belongs to the driver/platform rather than SkiaSharp.

### Next Questions

- Does the device-plus-command-queue minimal repro hang outside the SkiaSharp test host on the affected x64 pool?
- Does moving the same test leg to an Apple Silicon hosted agent eliminate the shutdown hang and permit Metal goldens to run?
- Can the pipeline add a bounded test-host hang diagnostic so future hangs fail with evidence before the 180-minute job timeout?

### Resolution Proposals

**Hypothesis:** The x64 Azure DevOps virtualized Metal driver leaves an internal dispatch queue unsignaled after MTLCommandQueue creation, preventing orderly test-host shutdown; the issue is most likely an infrastructure/driver limitation exposed by the GPU-policy change rather than a rendering correctness defect.

1. **Move the Metal CI leg to Apple Silicon** — fix, confidence 0.86 (86%), cost/m, validated=untested
   - Run the macOS Metal tests on an Apple Silicon pool with real Metal hardware, then remove the per-leg Metal opt-out after confirming Ganesh and Graphite goldens and reliable host shutdown.
2. **Isolate the driver behavior with a minimal native repro** — investigation, confidence 0.94 (94%), cost/s, validated=untested
   - Build a minimal macOS program that creates MTLCreateSystemDefaultDevice, calls newCommandQueue, releases both objects, and exits. Use the result to determine whether the issue should be reported to the hosted-pool/Apple driver owner and to document the exact pool limitation.
3. **Retain the explicit CI opt-out until hardware changes** — workaround, confidence 0.99 (99%), cost/xs, validated=yes
   - Keep the current SKIASHARP_TEST_SKIP_GPU declaration as the short-term mitigation so the leg completes and publishes non-Metal results. This preserves CI reliability but leaves Metal coverage absent.

**Recommended proposal:** Move the Metal CI leg to Apple Silicon

**Why:** It addresses the stated infrastructure limitation without weakening the required-backend policy and may also resolve the related Apple simulator/Catalyst coverage gaps tracked by the neighboring issues.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.95 (95%) |
| Reason | The current repository confirms the explicit workaround but not a durable fix; infrastructure validation and a minimal driver repro are needed before changing the opt-out. |
| Suggested repro platform | macos |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the issue classification and mark the issue triaged. | labels=type/bug, area/Build, os/macOS, backend/Metal, tenet/reliability, triage/triaged |
| link-related | low | 0.94 (94%) | Cross-reference the related Metal and GPU-policy work tracked by #4555, #4575, #4591, and #4599. | linkedIssue=#4591 |
| add-comment | medium | 0.90 (90%) | Summarize the confirmed YAML workaround and request Apple Silicon/minimal-repro investigation. | — |

**Comment draft for `add-comment`:**

```markdown
The current source still explicitly opts ganesh-metal and graphite-metal out on the x64 macOS pool because the virtualized Metal command-queue path can hang host shutdown. The renderers probe the device before queue creation, but the reported driver behavior remains an infrastructure limitation rather than a resolved SkiaSharp bug. The next useful checks are an Apple Silicon macOS leg and a minimal device-plus-command-queue repro outside SkiaSharp; please keep the explicit opt-out until those are verified.
```

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4598,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-20T04:30:00Z",
    "currentLabels": [
      "type/bug",
      "os/macOS",
      "backend/Metal",
      "area/Tests"
    ]
  },
  "summary": "The x64 Azure DevOps macOS test leg can hang for the full 180-minute timeout after virtualized Metal device and command-queue initialization, publishing no test results or TRX artifacts.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/Build",
      "confidence": 0.88
    },
    "platforms": [
      "os/macOS"
    ],
    "backends": [
      "backend/Metal"
    ],
    "tenets": [
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": true,
      "errorType": "platform-specific",
      "errorMessage": "The macOS test host hangs during shutdown until the 180-minute job timeout; no TRX files are published.",
      "reproQuality": "partial",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run the tests-netcore macOS job on the Azure DevOps hosted x64 pool.",
        "Allow Ganesh Metal or Graphite Metal initialization to call MTLCreateSystemDefaultDevice and create a command queue on the virtualized Metal driver.",
        "Observe that the test host does not complete shutdown, the job reaches the 180-minute timeout, and no TRX files are available for publication."
      ],
      "environmentDetails": "Azure DevOps dnceng-public mono-SkiaSharp macOS hosted agent, x64 architecture, nightly/CI SkiaSharp, net10.0.",
      "relatedIssues": [
        4555,
        4575,
        4591,
        4599
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4555",
          "description": "Related iOS simulator Graphite Metal limitation."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4591",
          "description": "Tracking issue for re-enabling currently opted-out GPU backends."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4599",
          "description": "Related Mac Catalyst Metal GPU-family limitation."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4575",
          "description": "Change that made GPU backends required and replaced runtime skips with declared CI opt-outs."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "Nightly / CI"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current YAML still opts Ganesh Metal and Graphite Metal out on the macOS leg, and the current renderer code still performs the Metal bring-up path described by the report."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.91,
      "reason": "The issue attributes the hang to removing the prior runtime x64 Azure DevOps guard in PR #4575; the current code now relies on a CI opt-out, so the failure is a regression in test-leg behavior after GPU tests became required.",
      "workedInVersion": "Before PR #4575",
      "brokeInVersion": "After PR #4575"
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.97,
      "reason": "The current test pipeline retains the exact macOS Metal opt-out and no Apple Silicon migration or native minimal repro fix is present in the inspected repository files."
    }
  },
  "analysis": {
    "summary": "The macOS x64 CI pool exposes virtualized Metal whose command-queue creation can leave dispatch state that prevents the test host from exiting. The pipeline currently avoids the hang by declaring ganesh-metal and graphite-metal in SKIASHARP_TEST_SKIP_GPU, but that removes Metal coverage and does not establish whether the behavior is a SkiaSharp defect or an Apple/virtual-driver limitation. The likely durable path is an Apple Silicon macOS pool, supplemented by a minimal device-plus-command-queue repro to isolate the driver behavior.",
    "rationale": "This is a reproducible CI reliability failure with severe loss of test-leg coverage, not an ordinary rendering assertion. The affected code and YAML are in the test/CI surface, so area/Build is the closest supported taxonomy value; macOS and Metal are explicit. The report claims a regression after #4575, while current source evidence shows the workaround remains active and the underlying infrastructure limitation is unresolved.",
    "keySignals": [
      {
        "text": "The job ran 168 minutes with no output and was killed at the 180-minute timeout; no TRX files were found.",
        "source": "issue body",
        "interpretation": "A hung host hides all results from the leg and makes unrelated regressions invisible."
      },
      {
        "text": "Merely calling MTLCreateSystemDefaultDevice + newCommandQueue on the x64 virtualized driver leaves state that never signals.",
        "source": "issue body",
        "interpretation": "The failure boundary is Metal driver initialization/shutdown, before meaningful Skia rendering."
      },
      {
        "text": "scripts/azure-templates-stages-tests.yml declares SKIASHARP_TEST_SKIP_GPU: ganesh-metal,graphite-metal for tests_netcore_macos.",
        "source": "code investigation",
        "interpretation": "The repository acknowledges and currently mitigates the limitation, but at the cost of Metal coverage."
      },
      {
        "text": "Both renderers probe Metal GPU families before allocating a command queue.",
        "source": "code investigation",
        "interpretation": "Current code already avoids queue creation when the device lacks a supported family, but a device that passes the probe can still expose the reported shutdown hazard."
      }
    ],
    "codeInvestigation": [
      {
        "file": "scripts/azure-templates-stages-tests.yml",
        "lines": "94-105",
        "finding": "The tests_netcore_macos job runs on the configured macOS pool and explicitly sets SKIASHARP_TEST_SKIP_GPU to ganesh-metal,graphite-metal, with an inline explanation that the x64 virtualized driver can hang host shutdown after Metal command-queue creation.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GaneshMetalRenderer.cs",
        "lines": "22-58",
        "finding": "Ganesh Metal creates the system device, checks for a supported GPU family, then calls newCommandQueue and performs rendering; queue and device are released in finally. The queue creation is therefore a direct candidate for the reported shutdown interaction.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Visual/Renderers/GraphiteMetalRenderer.cs",
        "lines": "22-66",
        "finding": "Graphite Metal follows the same device-family probe and newCommandQueue sequence, then creates the Graphite context and submits work; it independently shares the reported initialization path.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs",
        "lines": "35-61",
        "finding": "Metal backends are required on Apple platforms unless disabled by the per-agent opt-out, so removing the YAML declaration without fixing the pool would turn the hang/bring-up limitation into a failing required backend.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/gpu-test-policy.md",
        "lines": "7-25, 55-72",
        "finding": "The documented policy treats explicit per-agent opt-outs as the supported mechanism for environment limitations and requires them to be removed when the agent gains capability.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Keep ganesh-metal and graphite-metal explicitly listed in SKIASHARP_TEST_SKIP_GPU on the x64 macOS pool so the test host does not enter the known virtualized-Metal path.",
      "Run the macOS Metal leg on an Apple Silicon agent with real Metal hardware instead of the x64 virtualized pool.",
      "Create a native minimal repro that only creates the default Metal device and command queue, then exits, to determine whether the shutdown hang belongs to the driver/platform rather than SkiaSharp."
    ],
    "nextQuestions": [
      "Does the device-plus-command-queue minimal repro hang outside the SkiaSharp test host on the affected x64 pool?",
      "Does moving the same test leg to an Apple Silicon hosted agent eliminate the shutdown hang and permit Metal goldens to run?",
      "Can the pipeline add a bounded test-host hang diagnostic so future hangs fail with evidence before the 180-minute job timeout?"
    ],
    "errorFingerprint": "macos-x64-virtualized-metal-command-queue-shutdown-hang",
    "resolution": {
      "hypothesis": "The x64 Azure DevOps virtualized Metal driver leaves an internal dispatch queue unsignaled after MTLCommandQueue creation, preventing orderly test-host shutdown; the issue is most likely an infrastructure/driver limitation exposed by the GPU-policy change rather than a rendering correctness defect.",
      "proposals": [
        {
          "title": "Move the Metal CI leg to Apple Silicon",
          "description": "Run the macOS Metal tests on an Apple Silicon pool with real Metal hardware, then remove the per-leg Metal opt-out after confirming Ganesh and Graphite goldens and reliable host shutdown.",
          "category": "fix",
          "confidence": 0.86,
          "effort": "cost/m",
          "validated": "untested"
        },
        {
          "title": "Isolate the driver behavior with a minimal native repro",
          "description": "Build a minimal macOS program that creates MTLCreateSystemDefaultDevice, calls newCommandQueue, releases both objects, and exits. Use the result to determine whether the issue should be reported to the hosted-pool/Apple driver owner and to document the exact pool limitation.",
          "category": "investigation",
          "confidence": 0.94,
          "effort": "cost/s",
          "validated": "untested"
        },
        {
          "title": "Retain the explicit CI opt-out until hardware changes",
          "description": "Keep the current SKIASHARP_TEST_SKIP_GPU declaration as the short-term mitigation so the leg completes and publishes non-Metal results. This preserves CI reliability but leaves Metal coverage absent.",
          "category": "workaround",
          "confidence": 0.99,
          "effort": "cost/xs",
          "validated": "yes"
        }
      ],
      "recommendedProposal": "Move the Metal CI leg to Apple Silicon",
      "recommendedReason": "It addresses the stated infrastructure limitation without weakening the required-backend policy and may also resolve the related Apple simulator/Catalyst coverage gaps tracked by the neighboring issues."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.95,
      "reason": "The current repository confirms the explicit workaround but not a durable fix; infrastructure validation and a minimal driver repro are needed before changing the opt-out.",
      "suggestedReproPlatform": "macos"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the issue classification and mark the issue triaged.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/Build",
          "os/macOS",
          "backend/Metal",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Cross-reference the related Metal and GPU-policy work tracked by #4555, #4575, #4591, and #4599.",
        "risk": "low",
        "confidence": 0.94,
        "linkedIssue": 4591
      },
      {
        "type": "add-comment",
        "description": "Summarize the confirmed YAML workaround and request Apple Silicon/minimal-repro investigation.",
        "risk": "medium",
        "confidence": 0.9,
        "comment": "The current source still explicitly opts ganesh-metal and graphite-metal out on the x64 macOS pool because the virtualized Metal command-queue path can hang host shutdown. The renderers probe the device before queue creation, but the reported driver behavior remains an infrastructure limitation rather than a resolved SkiaSharp bug. The next useful checks are an Apple Silicon macOS leg and a minimal device-plus-command-queue repro outside SkiaSharp; please keep the explicit opt-out until those are verified."
      }
    ]
  }
}
```

</details>
