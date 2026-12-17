# Issue Triage Report — #5520

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-15T04:30:00Z |
| Type | type/bug (0.96 (96%)) |
| Area | area/libSkiaSharp.native (0.99 (99%)) |
| Suggested action | needs-investigation (0.93 (93%)) |

**Issue Summary:** A Black Duck scan of SkiaSharp 4.153.2 native binaries reported findings in bundled libjpeg-turbo 3.1.4, libpng 1.6.58, and zlib 1.3.2 across Windows and Linux assets, and requested dependency updates or reachability confirmation.

**Analysis:** The issue concerns native dependency composition and vulnerability reachability rather than a reported SkiaSharp API failure. The repository's dependency documentation identifies libpng, zlib, and libjpeg-turbo as active security-relevant dependencies used across platforms. Current cgmanifest metadata records libpng 1.6.59 and zlib 1.4, but still records libjpeg-turbo 3.1.4.1; the closed assessment PR states that libpng's affected pnm2png component is excluded, Skia's progressive reader avoids the reported png_read_end ordering, and no SkiaSharp trigger path was identified for gzwrite, while final binary retention was not verified.

**Recommendations:** **needs-investigation** — The report is well specified and partially addressed by later metadata updates, but libjpeg-turbo remains at the reported pin and binary reachability is not verified.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/libSkiaSharp.native |
| Platforms | — |
| Backends | — |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Scan the shipped SkiaSharp 4.153.2 native binaries with Black Duck.
2. Observe findings for libjpeg-turbo, libpng, and zlib in the listed Windows and Linux binaries.

**Environment:** Black Duck scan dated 2026-10-29; Windows Server 2022/2026 and Linux Alpine were reported; all listed native binaries were affected.

**Related issues:** #3679, #3689, #5558

**Repository links:**
- https://github.com/libjpeg-turbo/libjpeg-turbo/issues/911 — Upstream reference supplied for the libjpeg-turbo finding.
- https://github.com/pnggroup/libpng/issues/794 — Upstream reference supplied for the libpng finding.
- https://github.com/mono/SkiaSharp/pull/5558 — Closed investigation PR assessing the reported dependency findings without changing dependency pins.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | other |
| Error message | Black Duck reported vulnerabilities in bundled native third-party libraries; no runtime failure was reported. |
| Repro quality | complete |
| Target frameworks | 4.153.2 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.153.2, libjpeg-turbo 3.1.4, libpng 1.6.58, zlib 1.3.2 |
| Worked in | unknown |
| Broke in | unknown |
| Current relevance | likely |
| Relevance reason | The current cgmanifest still records libjpeg-turbo 3.1.4.1, while libpng and zlib have advanced; the requested libjpeg update and binary reachability verification remain unresolved in this checkout. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.91 (91%) |
| Reason | The linked assessment PR was closed with no dependency changes, and current metadata still pins libjpeg-turbo to 3.1.4.1. Current metadata does show libpng 1.6.59 and zlib 1.4, but that does not resolve the entire report or prove shipped-binary reachability. |
| Related PRs | #5558 |
| Related commits | — |
| Fixed in version | 4.160.0-unreleased (libpng/zlib only; libjpeg-turbo remains unresolved) |

## Analysis

### Technical Summary

The issue concerns native dependency composition and vulnerability reachability rather than a reported SkiaSharp API failure. The repository's dependency documentation identifies libpng, zlib, and libjpeg-turbo as active security-relevant dependencies used across platforms. Current cgmanifest metadata records libpng 1.6.59 and zlib 1.4, but still records libjpeg-turbo 3.1.4.1; the closed assessment PR states that libpng's affected pnm2png component is excluded, Skia's progressive reader avoids the reported png_read_end ordering, and no SkiaSharp trigger path was identified for gzwrite, while final binary retention was not verified.

### Rationale

Classified as a native bug because the requested outcome is correction or confirmation of shipped native dependency contents. The report supplies exact versions, advisories, affected binaries, and scan context, so repro quality is complete for a dependency audit even though no runtime crash is shown. It needs investigation because one dependency remains at the reported version and source-level exclusions do not prove what symbols are retained in every shipped binary.

### Key Signals

- "Requested libjpeg-turbo 3.2.1 and libpng 1.6.59, and confirmation of gz_vacate and png_read_end reachability." — **issue body** (The issue requires both dependency updates and binary/source reachability analysis.)
- "libpng is 1.6.59 and zlib is 1.4 in current cgmanifest.json; libjpeg-turbo is 3.1.4.1." — **cgmanifest.json:7-56** (Later updates addressed two components, but libjpeg-turbo remains the unresolved requested dependency.)
- "pnm2png is excluded; Skia's progressive reader avoids the affected png_read_end sequence; no SkiaSharp trigger path identified for zlib." — **PR #5558 body** (The assessment reduces likely exposure but explicitly does not verify final binary retention.)
- "SkiaSharp uses libpng, zlib, and libjpeg-turbo to process untrusted input on all platforms." — **documentation/dev/dependencies.md:14-28** (These are in scope for native security and reliability triage.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `cgmanifest.json` | 7-56 | direct | The component manifest records libpng 1.6.59, zlib 1.4, and libjpeg-turbo 3.1.4.1 with Skia dependency revisions and version sources. |
| `documentation/dev/dependencies.md` | 14-28 | related | The dependency guide identifies libpng, zlib, and libjpeg-turbo as security-relevant dependencies used to process untrusted input on all platforms. |
| `documentation/dev/dependencies.md` | 45-67 | context | The guide explains that cgmanifest tracks canonical upstream names and Skia dependency identities for CVE detection, so manifest and DEPS evidence must stay aligned. |
| `documentation/docfx/releases/4.160.0-unreleased.md` | 35-35 | direct | The unreleased notes document libpng 1.6.59 and zlib 1.4 refreshes but do not list a libjpeg-turbo refresh. |

### Workarounds

- For consumers needing an immediate mitigation, avoid decoding untrusted JPEG/PNG input until a native dependency update or binary reachability verification is published.
- Use a release containing the later libpng/zlib updates where available, but this does not address the remaining libjpeg-turbo pin.

### Next Questions

- Which mono/skia DEPS revision produced the native binaries scanned as SkiaSharp 4.153.2?
- Do the shipped binaries retain the reported zlib gz* API and the affected libpng sequential-reader path after linking and dead-code elimination?
- Is there a reviewed libjpeg-turbo 3.2.1 commit compatible with the active Skia fork and all supported native targets?

### Resolution Proposals

**Hypothesis:** The scan reflects a mixed dependency state: libpng and zlib were later refreshed, but libjpeg-turbo remains on the older pin; source-level exclusions and build configuration alone are insufficient to establish binary reachability.

1. **Update libjpeg-turbo and verify native binaries** — fix, confidence 0.88 (88%), cost/m
   - Land the dependency update through the mono/skia fork, synchronize cgmanifest metadata, rebuild the affected native assets, and inspect symbols and codec call paths for all supported binary families.
2. **Complete binary reachability audit** — investigation, confidence 0.94 (94%), cost/s
   - Before changing dependencies, inspect the exact 4.153.2 build inputs and produced binaries to document whether gz_vacate, pnm2png, and the reported libpng read ordering can be reached.

**Recommended proposal:** Complete binary reachability audit

**Why:** The existing assessment provides source-level conclusions but explicitly leaves final binary retention unverified; that evidence is needed to distinguish a real shipped exposure from a non-reachable scanner match and to choose the correct dependency update scope.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.93 (93%) |
| Reason | The report is well specified and partially addressed by later metadata updates, but libjpeg-turbo remains at the reported pin and binary reachability is not verified. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply native-library bug, reliability, and triage labels. | labels=type/bug, area/libSkiaSharp.native, tenet/reliability, triage/triaged |
| link-related | low | 0.90 (90%) | Link the completed native dependency tracking issues and the closed assessment PR as related evidence. | linkedIssue=#5558 |
| add-comment | high | 0.82 (82%) | Provide the maintainer with the current dependency-state and binary-verification findings for follow-up. | — |

**Comment draft for `add-comment`:**

```markdown
The current repository metadata shows libpng 1.6.59 and zlib 1.4, but libjpeg-turbo remains at 3.1.4.1. PR #5558 documented source-level conclusions for the libpng and zlib findings but did not verify final binary retention. This issue still needs a mono/skia dependency review and a binary reachability audit before it can be closed.
```

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5520,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-15T04:30:00Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "A Black Duck scan of SkiaSharp 4.153.2 native binaries reported findings in bundled libjpeg-turbo 3.1.4, libpng 1.6.58, and zlib 1.3.2 across Windows and Linux assets, and requested dependency updates or reachability confirmation.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.96
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "other",
      "errorMessage": "Black Duck reported vulnerabilities in bundled native third-party libraries; no runtime failure was reported.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "4.153.2"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Scan the shipped SkiaSharp 4.153.2 native binaries with Black Duck.",
        "Observe findings for libjpeg-turbo, libpng, and zlib in the listed Windows and Linux binaries."
      ],
      "environmentDetails": "Black Duck scan dated 2026-10-29; Windows Server 2022/2026 and Linux Alpine were reported; all listed native binaries were affected.",
      "relatedIssues": [
        3679,
        3689,
        5558
      ],
      "repoLinks": [
        {
          "url": "https://github.com/libjpeg-turbo/libjpeg-turbo/issues/911",
          "description": "Upstream reference supplied for the libjpeg-turbo finding."
        },
        {
          "url": "https://github.com/pnggroup/libpng/issues/794",
          "description": "Upstream reference supplied for the libpng finding."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5558",
          "description": "Closed investigation PR assessing the reported dependency findings without changing dependency pins."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.153.2",
        "libjpeg-turbo 3.1.4",
        "libpng 1.6.58",
        "zlib 1.3.2"
      ],
      "workedIn": "unknown",
      "brokeIn": "unknown",
      "currentRelevance": "likely",
      "relevanceReason": "The current cgmanifest still records libjpeg-turbo 3.1.4.1, while libpng and zlib have advanced; the requested libjpeg update and binary reachability verification remain unresolved in this checkout."
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.91,
      "reason": "The linked assessment PR was closed with no dependency changes, and current metadata still pins libjpeg-turbo to 3.1.4.1. Current metadata does show libpng 1.6.59 and zlib 1.4, but that does not resolve the entire report or prove shipped-binary reachability.",
      "relatedPRs": [
        5558
      ],
      "fixedInVersion": "4.160.0-unreleased (libpng/zlib only; libjpeg-turbo remains unresolved)"
    }
  },
  "analysis": {
    "summary": "The issue concerns native dependency composition and vulnerability reachability rather than a reported SkiaSharp API failure. The repository's dependency documentation identifies libpng, zlib, and libjpeg-turbo as active security-relevant dependencies used across platforms. Current cgmanifest metadata records libpng 1.6.59 and zlib 1.4, but still records libjpeg-turbo 3.1.4.1; the closed assessment PR states that libpng's affected pnm2png component is excluded, Skia's progressive reader avoids the reported png_read_end ordering, and no SkiaSharp trigger path was identified for gzwrite, while final binary retention was not verified.",
    "rationale": "Classified as a native bug because the requested outcome is correction or confirmation of shipped native dependency contents. The report supplies exact versions, advisories, affected binaries, and scan context, so repro quality is complete for a dependency audit even though no runtime crash is shown. It needs investigation because one dependency remains at the reported version and source-level exclusions do not prove what symbols are retained in every shipped binary.",
    "keySignals": [
      {
        "text": "Requested libjpeg-turbo 3.2.1 and libpng 1.6.59, and confirmation of gz_vacate and png_read_end reachability.",
        "source": "issue body",
        "interpretation": "The issue requires both dependency updates and binary/source reachability analysis."
      },
      {
        "text": "libpng is 1.6.59 and zlib is 1.4 in current cgmanifest.json; libjpeg-turbo is 3.1.4.1.",
        "source": "cgmanifest.json:7-56",
        "interpretation": "Later updates addressed two components, but libjpeg-turbo remains the unresolved requested dependency."
      },
      {
        "text": "pnm2png is excluded; Skia's progressive reader avoids the affected png_read_end sequence; no SkiaSharp trigger path identified for zlib.",
        "source": "PR #5558 body",
        "interpretation": "The assessment reduces likely exposure but explicitly does not verify final binary retention."
      },
      {
        "text": "SkiaSharp uses libpng, zlib, and libjpeg-turbo to process untrusted input on all platforms.",
        "source": "documentation/dev/dependencies.md:14-28",
        "interpretation": "These are in scope for native security and reliability triage."
      }
    ],
    "codeInvestigation": [
      {
        "file": "cgmanifest.json",
        "lines": "7-56",
        "finding": "The component manifest records libpng 1.6.59, zlib 1.4, and libjpeg-turbo 3.1.4.1 with Skia dependency revisions and version sources.",
        "relevance": "direct"
      },
      {
        "file": "documentation/dev/dependencies.md",
        "lines": "14-28",
        "finding": "The dependency guide identifies libpng, zlib, and libjpeg-turbo as security-relevant dependencies used to process untrusted input on all platforms.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/dependencies.md",
        "lines": "45-67",
        "finding": "The guide explains that cgmanifest tracks canonical upstream names and Skia dependency identities for CVE detection, so manifest and DEPS evidence must stay aligned.",
        "relevance": "context"
      },
      {
        "file": "documentation/docfx/releases/4.160.0-unreleased.md",
        "lines": "35-35",
        "finding": "The unreleased notes document libpng 1.6.59 and zlib 1.4 refreshes but do not list a libjpeg-turbo refresh.",
        "relevance": "direct"
      }
    ],
    "workarounds": [
      "For consumers needing an immediate mitigation, avoid decoding untrusted JPEG/PNG input until a native dependency update or binary reachability verification is published.",
      "Use a release containing the later libpng/zlib updates where available, but this does not address the remaining libjpeg-turbo pin."
    ],
    "nextQuestions": [
      "Which mono/skia DEPS revision produced the native binaries scanned as SkiaSharp 4.153.2?",
      "Do the shipped binaries retain the reported zlib gz* API and the affected libpng sequential-reader path after linking and dead-code elimination?",
      "Is there a reviewed libjpeg-turbo 3.2.1 commit compatible with the active Skia fork and all supported native targets?"
    ],
    "resolution": {
      "hypothesis": "The scan reflects a mixed dependency state: libpng and zlib were later refreshed, but libjpeg-turbo remains on the older pin; source-level exclusions and build configuration alone are insufficient to establish binary reachability.",
      "proposals": [
        {
          "title": "Update libjpeg-turbo and verify native binaries",
          "description": "Land the dependency update through the mono/skia fork, synchronize cgmanifest metadata, rebuild the affected native assets, and inspect symbols and codec call paths for all supported binary families.",
          "category": "fix",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Complete binary reachability audit",
          "description": "Before changing dependencies, inspect the exact 4.153.2 build inputs and produced binaries to document whether gz_vacate, pnm2png, and the reported libpng read ordering can be reached.",
          "category": "investigation",
          "confidence": 0.94,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Complete binary reachability audit",
      "recommendedReason": "The existing assessment provides source-level conclusions but explicitly leaves final binary retention unverified; that evidence is needed to distinguish a real shipped exposure from a non-reachable scanner match and to choose the correct dependency update scope."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.93,
      "reason": "The report is well specified and partially addressed by later metadata updates, but libjpeg-turbo remains at the reported pin and binary reachability is not verified.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply native-library bug, reliability, and triage labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the completed native dependency tracking issues and the closed assessment PR as related evidence.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 5558
      },
      {
        "type": "add-comment",
        "description": "Provide the maintainer with the current dependency-state and binary-verification findings for follow-up.",
        "risk": "high",
        "confidence": 0.82,
        "comment": "The current repository metadata shows libpng 1.6.59 and zlib 1.4, but libjpeg-turbo remains at 3.1.4.1. PR #5558 documented source-level conclusions for the libpng and zlib findings but did not verify final binary retention. This issue still needs a mono/skia dependency review and a binary reachability audit before it can be closed."
      }
    ]
  }
}
```

</details>
