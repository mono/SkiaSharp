# Issue Triage Report — #4604

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-21T04:25:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/Build (0.93 (93%)) |
| Suggested action | needs-investigation (0.91 (91%)) |

**Issue Summary:** The ganesh-gl test host segfaults in Mesa llvmpipe's LLVM shader JIT when a runtime-blender shader is drawn on Linux and Windows, while the same tests pass with Mesa softpipe.

**Analysis:** The failure is outside the managed bindings and SkiaSharp C API: Mesa llvmpipe's LLVM shader compiler crashes while compiling the fragment shader emitted for a runtime blender combined with a color shader. The repository's GPU tests exercise this path in SKBlenderTest, while the Linux and Windows provisioning scripts explicitly select softpipe to avoid the native process crash. The issue remains relevant as an upstream-driver investigation, but softpipe preserves the required GL 3.0 coverage and currently provides a complete CI workaround.

**Recommendations:** **needs-investigation** — The crash is fully reproduced and mitigated in CI, but the upstream llvmpipe defect remains unresolved and needs a minimized reproducer or a confirmed Mesa fix.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/Build |
| Platforms | os/Linux, os/Windows-Classic |
| Backends | backend/OpenGL |
| Tenets | tenet/reliability, tenet/compatibility |
| Perf | — |
| Partner | — |
| Current labels | type/bug, os/Linux, backend/OpenGL, area/Tests, os/Windows |

## Evidence

### Reproduction

1. Run ganesh-gl GPU tests with Mesa software OpenGL and GALLIUM_DRIVER=llvmpipe.
2. Execute SKBlenderTest GPU cases that combine SKShader.CreateColor with an SKRuntimeEffect-built SKBlender.
3. Observe a native host crash in Mesa's LLVM JIT; rerun with GALLIUM_DRIVER=softpipe and the identical tests pass.

**Environment:** Linux Ubuntu 24.04 under Xvfb with Mesa 25.2.8/LLVM 20.1.2; Windows mesa-dist-win Mesa 26.1.3/LLVM 22.1.8. llvmpipe crashes on both; softpipe passes 116/116.

**Related issues:** #4590

**Repository links:**
- https://gitlab.freedesktop.org/mesa/mesa — Upstream Mesa project for filing the llvmpipe/LLVM shader JIT defect.

**Code snippets:**

```csharp
SKRuntimeEffect.BuildBlender with uniform blender b and b.eval(src, dst), SKBlender.CreateBlendMode(mode), and SKShader.CreateColor.
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | crash |
| Error message | Linux SIGSEGV (exit 139) in LLVMTypeOf through Mesa llvmpipe; Windows 0xC0000005 |
| Repro quality | complete |
| Target frameworks | nightly / CI main |

**Stack trace:**

```text
LLVMTypeOf -> llvmpipe/gallivm -> GrGLOpsRenderPass::onDraw -> FillRectOpImpl::onExecute -> skgpu::ganesh::OpsTask::onExecute -> SkSurface::readPixels -> sk_surface_read_pixels
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | nightly / main, Mesa 25.2.8, Mesa 26.1.3, LLVM 20.1.2, LLVM 22.1.8 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The issue is tracked by current CI configuration and the source still deliberately selects softpipe for both desktop GL legs. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | False |
| Confidence | 0.98 (98%) |
| Reason | The reporter states ganesh-gl had never run successfully on the affected Linux and Windows CI legs, so there is no known previously working SkiaSharp version. |
| Worked in version | N/A |
| Broke in version | N/A |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.94 (94%) |
| Reason | PR #4605 enables the desktop GL legs but intentionally pins softpipe; it records the llvmpipe crash as unresolved rather than fixing the Mesa JIT defect. |
| Related PRs | #4605 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The failure is outside the managed bindings and SkiaSharp C API: Mesa llvmpipe's LLVM shader compiler crashes while compiling the fragment shader emitted for a runtime blender combined with a color shader. The repository's GPU tests exercise this path in SKBlenderTest, while the Linux and Windows provisioning scripts explicitly select softpipe to avoid the native process crash. The issue remains relevant as an upstream-driver investigation, but softpipe preserves the required GL 3.0 coverage and currently provides a complete CI workaround.

### Rationale

This is a reproducible high-impact native crash in a required OpenGL CI backend, so it is a bug with reliability and compatibility impact. The affected platforms and backend are explicit. Source inspection confirms the test path and the existing softpipe mitigation; PR #4605 is related infrastructure work, not a fix for llvmpipe, so the recommended disposition is continued investigation/upstream reproduction rather than closure as fixed.

### Key Signals

- "LLVMTypeOf ... llvmpipe/gallivm ... GrGLOpsRenderPass::onDraw" — **issue body** (The native crash occurs in Mesa's LLVM JIT during shader compilation, below SkiaSharp.)
- "llvmpipe crashes on Linux and Windows, while softpipe runs the identical tests green" — **issue body** (The workaround is deterministic and isolates the failure to llvmpipe rather than the test semantics.)
- "See #4604 to move back to llvmpipe" — **scripts/infra/tests/start-xvfb.sh:10-18** (Linux CI deliberately tracks this issue while using softpipe.)
- "softpipe, not llvmpipe ... Reproduced on Mesa 25.2 ... and 26.1 ..." — **scripts/infra/tests/windows/install-mesa-gl.ps1:36-45** (Windows CI independently records the same cross-version driver limitation.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `tests/Tests/SkiaSharp/SKBlenderTest.cs` | 73-105 | direct | The GPU surface tests compare blend modes with runtime blenders; the two shader variants apply SKShader.CreateColor and are the reported failing cases. |
| `tests/Tests/SkiaSharp/SKBlenderTest.cs` | 156-177 | direct | GetRuntimeBlenderForBlendMode builds the runtime blender using uniform blender b, b.eval(src, dst), and SKBlender.CreateBlendMode, matching the issue's reproducer. |
| `scripts/infra/tests/start-xvfb.sh` | 8-19 | direct | Linux CI sets LIBGL_ALWAYS_SOFTWARE and GALLIUM_DRIVER=softpipe because llvmpipe's LLVM JIT crashes on the runtime-blender fragment shader. |
| `scripts/infra/tests/windows/install-mesa-gl.ps1` | 36-45 | direct | Windows Mesa provisioning selects softpipe and documents reproduction on Mesa 25.2/LLVM 20 and Mesa 26.1/LLVM 22. |
| `tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs` | 38-53 | related | ganesh-gl is required on desktop and Nano Server hosts, so an unmitigated driver crash can discard an entire required CI leg rather than be treated as an optional GPU skip. |
| `documentation/dev/gpu-test-policy.md` | 3-27 | context | The project policy requires configured GPU backends to fail loudly; the softpipe choice is therefore a provisioning workaround, not a silent test skip. |

**Error fingerprint:** `mesa-llvmpipe-LLVMTypeOf-runtime-blender-shader-segfault`

### Workarounds

- Keep GALLIUM_DRIVER=softpipe for Linux Xvfb and Windows Mesa provisioning; it passes the same runtime-blender tests and exposes GL 3.3, above Ganesh's GL 3.0 requirement.
- For local diagnosis, use a real hardware OpenGL driver or softpipe instead of llvmpipe until Mesa accepts and fixes a standalone reproducer.

### Next Questions

- Can the Skia-generated fragment shader be reduced to a standalone C/GLSL reproducer suitable for Mesa upstream?
- Does a newer Mesa/LLVM release fix the llvmpipe LLVMTypeOf crash without changing SkiaSharp?

### Resolution Proposals

**Hypothesis:** A Mesa llvmpipe LLVM shader-JIT defect is triggered by the fragment shader generated for an SKRuntimeEffect blender combined with a color shader; it is not caused by managed threading, context churn, or SkiaSharp binding ownership.

1. **Maintain softpipe CI mitigation** — workaround, confidence 0.98 (98%), cost/xs, validated=yes
   - Continue selecting Mesa softpipe on Linux and Windows CI while preserving ganesh-gl coverage; remove the mitigation only after an affected Mesa/LLVM combination is proven safe.
2. **File a minimized upstream Mesa reproducer** — investigation, confidence 0.86 (86%), cost/m, validated=untested
   - Capture the generated shader and reduce the runtime-blender case to a standalone Mesa/LLVM reproducer, then file it upstream. This is required to resolve the llvmpipe defect rather than only avoid it.

**Recommended proposal:** Maintain softpipe CI mitigation

**Why:** It is already implemented, reproducibly keeps both required desktop GL legs green, and avoids suppressing the backend tests while upstream investigation proceeds.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.91 (91%) |
| Reason | The crash is fully reproduced and mitigated in CI, but the upstream llvmpipe defect remains unresolved and needs a minimized reproducer or a confirmed Mesa fix. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the classified type, build area, platforms, OpenGL backend, reliability/compatibility tenets, and triaged marker. | labels=type/bug, area/Build, os/Linux, os/Windows-Classic, backend/OpenGL, tenet/reliability, tenet/compatibility, triage/triaged |
| link-related | low | 0.90 (90%) | Link the related CI crash investigation that motivated desktop GL serialization and provisioning changes. | linkedIssue=#4590 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4604,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-21T04:25:00Z",
    "currentLabels": [
      "type/bug",
      "os/Linux",
      "backend/OpenGL",
      "area/Tests",
      "os/Windows"
    ]
  },
  "summary": "The ganesh-gl test host segfaults in Mesa llvmpipe's LLVM shader JIT when a runtime-blender shader is drawn on Linux and Windows, while the same tests pass with Mesa softpipe.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/Build",
      "confidence": 0.93
    },
    "platforms": [
      "os/Linux",
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/OpenGL"
    ],
    "tenets": [
      "tenet/reliability",
      "tenet/compatibility"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "crash",
      "errorMessage": "Linux SIGSEGV (exit 139) in LLVMTypeOf through Mesa llvmpipe; Windows 0xC0000005",
      "stackTrace": "LLVMTypeOf -> llvmpipe/gallivm -> GrGLOpsRenderPass::onDraw -> FillRectOpImpl::onExecute -> skgpu::ganesh::OpsTask::onExecute -> SkSurface::readPixels -> sk_surface_read_pixels",
      "reproQuality": "complete",
      "targetFrameworks": [
        "nightly / CI main"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run ganesh-gl GPU tests with Mesa software OpenGL and GALLIUM_DRIVER=llvmpipe.",
        "Execute SKBlenderTest GPU cases that combine SKShader.CreateColor with an SKRuntimeEffect-built SKBlender.",
        "Observe a native host crash in Mesa's LLVM JIT; rerun with GALLIUM_DRIVER=softpipe and the identical tests pass."
      ],
      "codeSnippets": [
        "SKRuntimeEffect.BuildBlender with uniform blender b and b.eval(src, dst), SKBlender.CreateBlendMode(mode), and SKShader.CreateColor."
      ],
      "environmentDetails": "Linux Ubuntu 24.04 under Xvfb with Mesa 25.2.8/LLVM 20.1.2; Windows mesa-dist-win Mesa 26.1.3/LLVM 22.1.8. llvmpipe crashes on both; softpipe passes 116/116.",
      "relatedIssues": [
        4590
      ],
      "repoLinks": [
        {
          "url": "https://gitlab.freedesktop.org/mesa/mesa",
          "description": "Upstream Mesa project for filing the llvmpipe/LLVM shader JIT defect."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "nightly / main",
        "Mesa 25.2.8",
        "Mesa 26.1.3",
        "LLVM 20.1.2",
        "LLVM 22.1.8"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The issue is tracked by current CI configuration and the source still deliberately selects softpipe for both desktop GL legs."
    },
    "regression": {
      "isRegression": false,
      "confidence": 0.98,
      "reason": "The reporter states ganesh-gl had never run successfully on the affected Linux and Windows CI legs, so there is no known previously working SkiaSharp version.",
      "workedInVersion": "N/A",
      "brokeInVersion": "N/A"
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.94,
      "reason": "PR #4605 enables the desktop GL legs but intentionally pins softpipe; it records the llvmpipe crash as unresolved rather than fixing the Mesa JIT defect.",
      "relatedPRs": [
        4605
      ]
    }
  },
  "analysis": {
    "summary": "The failure is outside the managed bindings and SkiaSharp C API: Mesa llvmpipe's LLVM shader compiler crashes while compiling the fragment shader emitted for a runtime blender combined with a color shader. The repository's GPU tests exercise this path in SKBlenderTest, while the Linux and Windows provisioning scripts explicitly select softpipe to avoid the native process crash. The issue remains relevant as an upstream-driver investigation, but softpipe preserves the required GL 3.0 coverage and currently provides a complete CI workaround.",
    "rationale": "This is a reproducible high-impact native crash in a required OpenGL CI backend, so it is a bug with reliability and compatibility impact. The affected platforms and backend are explicit. Source inspection confirms the test path and the existing softpipe mitigation; PR #4605 is related infrastructure work, not a fix for llvmpipe, so the recommended disposition is continued investigation/upstream reproduction rather than closure as fixed.",
    "keySignals": [
      {
        "text": "LLVMTypeOf ... llvmpipe/gallivm ... GrGLOpsRenderPass::onDraw",
        "source": "issue body",
        "interpretation": "The native crash occurs in Mesa's LLVM JIT during shader compilation, below SkiaSharp."
      },
      {
        "text": "llvmpipe crashes on Linux and Windows, while softpipe runs the identical tests green",
        "source": "issue body",
        "interpretation": "The workaround is deterministic and isolates the failure to llvmpipe rather than the test semantics."
      },
      {
        "text": "See #4604 to move back to llvmpipe",
        "source": "scripts/infra/tests/start-xvfb.sh:10-18",
        "interpretation": "Linux CI deliberately tracks this issue while using softpipe."
      },
      {
        "text": "softpipe, not llvmpipe ... Reproduced on Mesa 25.2 ... and 26.1 ...",
        "source": "scripts/infra/tests/windows/install-mesa-gl.ps1:36-45",
        "interpretation": "Windows CI independently records the same cross-version driver limitation."
      }
    ],
    "codeInvestigation": [
      {
        "file": "tests/Tests/SkiaSharp/SKBlenderTest.cs",
        "lines": "73-105",
        "finding": "The GPU surface tests compare blend modes with runtime blenders; the two shader variants apply SKShader.CreateColor and are the reported failing cases.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKBlenderTest.cs",
        "lines": "156-177",
        "finding": "GetRuntimeBlenderForBlendMode builds the runtime blender using uniform blender b, b.eval(src, dst), and SKBlender.CreateBlendMode, matching the issue's reproducer.",
        "relevance": "direct"
      },
      {
        "file": "scripts/infra/tests/start-xvfb.sh",
        "lines": "8-19",
        "finding": "Linux CI sets LIBGL_ALWAYS_SOFTWARE and GALLIUM_DRIVER=softpipe because llvmpipe's LLVM JIT crashes on the runtime-blender fragment shader.",
        "relevance": "direct"
      },
      {
        "file": "scripts/infra/tests/windows/install-mesa-gl.ps1",
        "lines": "36-45",
        "finding": "Windows Mesa provisioning selects softpipe and documents reproduction on Mesa 25.2/LLVM 20 and Mesa 26.1/LLVM 22.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs",
        "lines": "38-53",
        "finding": "ganesh-gl is required on desktop and Nano Server hosts, so an unmitigated driver crash can discard an entire required CI leg rather than be treated as an optional GPU skip.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/gpu-test-policy.md",
        "lines": "3-27",
        "finding": "The project policy requires configured GPU backends to fail loudly; the softpipe choice is therefore a provisioning workaround, not a silent test skip.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Keep GALLIUM_DRIVER=softpipe for Linux Xvfb and Windows Mesa provisioning; it passes the same runtime-blender tests and exposes GL 3.3, above Ganesh's GL 3.0 requirement.",
      "For local diagnosis, use a real hardware OpenGL driver or softpipe instead of llvmpipe until Mesa accepts and fixes a standalone reproducer."
    ],
    "nextQuestions": [
      "Can the Skia-generated fragment shader be reduced to a standalone C/GLSL reproducer suitable for Mesa upstream?",
      "Does a newer Mesa/LLVM release fix the llvmpipe LLVMTypeOf crash without changing SkiaSharp?"
    ],
    "errorFingerprint": "mesa-llvmpipe-LLVMTypeOf-runtime-blender-shader-segfault",
    "resolution": {
      "hypothesis": "A Mesa llvmpipe LLVM shader-JIT defect is triggered by the fragment shader generated for an SKRuntimeEffect blender combined with a color shader; it is not caused by managed threading, context churn, or SkiaSharp binding ownership.",
      "proposals": [
        {
          "title": "Maintain softpipe CI mitigation",
          "description": "Continue selecting Mesa softpipe on Linux and Windows CI while preserving ganesh-gl coverage; remove the mitigation only after an affected Mesa/LLVM combination is proven safe.",
          "category": "workaround",
          "validated": "yes",
          "confidence": 0.98,
          "effort": "cost/xs"
        },
        {
          "title": "File a minimized upstream Mesa reproducer",
          "description": "Capture the generated shader and reduce the runtime-blender case to a standalone Mesa/LLVM reproducer, then file it upstream. This is required to resolve the llvmpipe defect rather than only avoid it.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.86,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Maintain softpipe CI mitigation",
      "recommendedReason": "It is already implemented, reproducibly keeps both required desktop GL legs green, and avoids suppressing the backend tests while upstream investigation proceeds."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.91,
      "reason": "The crash is fully reproduced and mitigated in CI, but the upstream llvmpipe defect remains unresolved and needs a minimized reproducer or a confirmed Mesa fix.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, build area, platforms, OpenGL backend, reliability/compatibility tenets, and triaged marker.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/Build",
          "os/Linux",
          "os/Windows-Classic",
          "backend/OpenGL",
          "tenet/reliability",
          "tenet/compatibility",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the related CI crash investigation that motivated desktop GL serialization and provisioning changes.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 4590
      }
    ]
  }
}
```

</details>
