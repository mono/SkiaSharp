# Issue Triage Report — #5618

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-10T04:18:04Z |
| Type | type/bug (0.84 (84%)) |
| Area | area/Docs (0.89 (89%)) |
| Suggested action | needs-investigation (0.88 (88%)) |

**Issue Summary:** The reporter states that clicking on skiasharp.com in a clean private browser session opens unauthorized third-party advertising redirects, rather than only serving project documentation and resources.

**Analysis:** The report concerns a potentially compromised or impersonating public website rather than the SkiaSharp runtime. The checked-in landing page references only local JavaScript assets, and the documentation workflow assembles those assets from this repository before deploying them to the docs-live branch; neither establishes what skiasharp.com currently serves. The related open issue #3638 contains an earlier independently filed report of the same domain serving untrusted script content, so maintainers should urgently investigate domain ownership, DNS, CDN configuration, and deployed assets outside this repository.

**Recommendations:** **needs-investigation** — The report is potentially high impact and corroborated by the related domain report, but it requires authorized investigation of live domain and hosting controls that are not represented in this repository.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/Docs |
| Platforms | — |
| Backends | — |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Open a clean private or incognito browser session with extensions disabled.
2. Navigate to https://skiasharp.com/.
3. Click the page body or interactive canvas elements.
4. Observe a popup or tab redirect to an external advertising domain.

**Environment:** Reported in clean private browser sessions with extensions disabled; no browser, operating system, redirect target, capture, or date-specific network evidence was supplied.

**Related issues:** #3638

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/3638 — Earlier open report describing skiasharp.com impersonation and injected third-party script content.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | other |
| Error message | Unauthorized popup redirects to third-party ad networks and external websites. |
| Repro quality | partial |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | unknown |
| Relevance reason | The report concerns externally served domain content rather than a versioned SkiaSharp package, and the behavior was not independently verified during this read-only triage. |

## Analysis

### Technical Summary

The report concerns a potentially compromised or impersonating public website rather than the SkiaSharp runtime. The checked-in landing page references only local JavaScript assets, and the documentation workflow assembles those assets from this repository before deploying them to the docs-live branch; neither establishes what skiasharp.com currently serves. The related open issue #3638 contains an earlier independently filed report of the same domain serving untrusted script content, so maintainers should urgently investigate domain ownership, DNS, CDN configuration, and deployed assets outside this repository.

### Rationale

This is classified as a bug because it reports harmful, incorrect public-site behavior rather than an API question or feature request. area/Docs is the closest supported area because the repository owns the checked-in documentation site and deployment workflow, although the suspected domain, registrar, DNS, CDN, or hosting cause is external to the source tree. High severity is appropriate for a potentially malicious redirect affecting site visitors, but confidence remains below certain because the behavior was not safely or independently reproduced here.

### Key Signals

- "Clicking anywhere on the landing page triggers unauthorized popup redirects to third-party ad networks and external websites." — **issue body** (Reports potentially harmful site behavior affecting visitors.)
- "Four days later, the problem is still there." — **issue comment** (A second reporter says the behavior persisted after the initial report.)
- "#3638 describes skiasharp.com as impersonating the project and serving an untrusted CloudFront-hosted script." — **related issue #3638** (An earlier independent report indicates this is likely a continuing domain or hosting concern.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `documentation/site/index.html` | 1-15, 20-26, 135 | direct | The checked-in landing page loads only local theme-init.js and site.js, while its external navigation links use rel=noopener; no third-party advertising script or popup redirect logic appears in the inspected markup. |
| `.github/workflows/build-site.yml` | 194-226, 383-440 | direct | The documentation workflow copies the checked-in landing-page assets into a site artifact and deploys that artifact to the docs-live branch, so the repository source does not identify any domain-side DNS, CDN, registrar, or post-deployment injection state. |
| `documentation/docfx/docfx.json` | 1-36 | context | DocFX builds documentation from repository content into output/site/docs and identifies the project as SkiaSharp; it contains no skiasharp.com host or external script configuration. |

**Error fingerprint:** `skiasharp-com-unauthorized-popup-redirect`

### Workarounds

- Until maintainers verify the domain, obtain packages from the SkiaSharp NuGet listing and source or releases from the mono/SkiaSharp GitHub repository rather than downloading software from skiasharp.com.

### Next Questions

- Which exact redirect URLs, timestamps, browser versions, and screenshots or HAR captures demonstrate the reported behavior?
- Does the current DNS and deployment configuration intentionally map skiasharp.com to the repository-managed docs-live content?
- Can a maintainer safely inspect the live response and CDN or registrar account history for unauthorized changes?

### Resolution Proposals

**Hypothesis:** The reported behavior is likely caused by a domain, DNS, CDN, registrar, or deployed-site compromise or impersonation outside the checked-in SkiaSharp source, rather than by the inspected landing-page source files.

1. **Investigate domain and deployed-site ownership** — investigation, confidence 0.90 (90%), cost/m, validated=untested
   - Have an authorized maintainer verify domain registration, DNS records, CDN configuration, deployment targets, and live response assets; remove any unauthorized mappings or scripts and rotate relevant credentials if compromise is confirmed.
2. **Use official package and repository channels** — workaround, confidence 0.95 (95%), cost/xs, validated=untested
   - Advise users to use the SkiaSharp NuGet package page and the mono/SkiaSharp GitHub repository for packages, source, and releases until the domain is verified.

**Recommended proposal:** Investigate domain and deployed-site ownership

**Why:** This is the only proposal that can determine whether a compromise or impersonation exists and restore a trustworthy public site.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.88 (88%) |
| Reason | The report is potentially high impact and corroborated by the related domain report, but it requires authorized investigation of live domain and hosting controls that are not represented in this repository. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.95 (95%) | Apply the bug, documentation, and reliability labels. | labels=type/bug, area/Docs, tenet/reliability |
| link-related | low | 0.92 (92%) | Link the earlier report of the same domain concern, #3638, for consolidated investigation. | linkedIssue=#3638 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5618,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-10T04:18:04Z"
  },
  "summary": "The reporter states that clicking on skiasharp.com in a clean private browser session opens unauthorized third-party advertising redirects, rather than only serving project documentation and resources.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.84
    },
    "area": {
      "value": "area/Docs",
      "confidence": 0.89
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
      "errorMessage": "Unauthorized popup redirects to third-party ad networks and external websites.",
      "reproQuality": "partial"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Open a clean private or incognito browser session with extensions disabled.",
        "Navigate to https://skiasharp.com/.",
        "Click the page body or interactive canvas elements.",
        "Observe a popup or tab redirect to an external advertising domain."
      ],
      "environmentDetails": "Reported in clean private browser sessions with extensions disabled; no browser, operating system, redirect target, capture, or date-specific network evidence was supplied.",
      "relatedIssues": [
        3638
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3638",
          "description": "Earlier open report describing skiasharp.com impersonation and injected third-party script content."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [],
      "currentRelevance": "unknown",
      "relevanceReason": "The report concerns externally served domain content rather than a versioned SkiaSharp package, and the behavior was not independently verified during this read-only triage."
    }
  },
  "analysis": {
    "summary": "The report concerns a potentially compromised or impersonating public website rather than the SkiaSharp runtime. The checked-in landing page references only local JavaScript assets, and the documentation workflow assembles those assets from this repository before deploying them to the docs-live branch; neither establishes what skiasharp.com currently serves. The related open issue #3638 contains an earlier independently filed report of the same domain serving untrusted script content, so maintainers should urgently investigate domain ownership, DNS, CDN configuration, and deployed assets outside this repository.",
    "rationale": "This is classified as a bug because it reports harmful, incorrect public-site behavior rather than an API question or feature request. area/Docs is the closest supported area because the repository owns the checked-in documentation site and deployment workflow, although the suspected domain, registrar, DNS, CDN, or hosting cause is external to the source tree. High severity is appropriate for a potentially malicious redirect affecting site visitors, but confidence remains below certain because the behavior was not safely or independently reproduced here.",
    "keySignals": [
      {
        "text": "Clicking anywhere on the landing page triggers unauthorized popup redirects to third-party ad networks and external websites.",
        "source": "issue body",
        "interpretation": "Reports potentially harmful site behavior affecting visitors."
      },
      {
        "text": "Four days later, the problem is still there.",
        "source": "issue comment",
        "interpretation": "A second reporter says the behavior persisted after the initial report."
      },
      {
        "text": "#3638 describes skiasharp.com as impersonating the project and serving an untrusted CloudFront-hosted script.",
        "source": "related issue #3638",
        "interpretation": "An earlier independent report indicates this is likely a continuing domain or hosting concern."
      }
    ],
    "codeInvestigation": [
      {
        "file": "documentation/site/index.html",
        "lines": "1-15, 20-26, 135",
        "finding": "The checked-in landing page loads only local theme-init.js and site.js, while its external navigation links use rel=noopener; no third-party advertising script or popup redirect logic appears in the inspected markup.",
        "relevance": "direct"
      },
      {
        "file": ".github/workflows/build-site.yml",
        "lines": "194-226, 383-440",
        "finding": "The documentation workflow copies the checked-in landing-page assets into a site artifact and deploys that artifact to the docs-live branch, so the repository source does not identify any domain-side DNS, CDN, registrar, or post-deployment injection state.",
        "relevance": "direct"
      },
      {
        "file": "documentation/docfx/docfx.json",
        "lines": "1-36",
        "finding": "DocFX builds documentation from repository content into output/site/docs and identifies the project as SkiaSharp; it contains no skiasharp.com host or external script configuration.",
        "relevance": "context"
      }
    ],
    "errorFingerprint": "skiasharp-com-unauthorized-popup-redirect",
    "workarounds": [
      "Until maintainers verify the domain, obtain packages from the SkiaSharp NuGet listing and source or releases from the mono/SkiaSharp GitHub repository rather than downloading software from skiasharp.com."
    ],
    "nextQuestions": [
      "Which exact redirect URLs, timestamps, browser versions, and screenshots or HAR captures demonstrate the reported behavior?",
      "Does the current DNS and deployment configuration intentionally map skiasharp.com to the repository-managed docs-live content?",
      "Can a maintainer safely inspect the live response and CDN or registrar account history for unauthorized changes?"
    ],
    "resolution": {
      "hypothesis": "The reported behavior is likely caused by a domain, DNS, CDN, registrar, or deployed-site compromise or impersonation outside the checked-in SkiaSharp source, rather than by the inspected landing-page source files.",
      "proposals": [
        {
          "title": "Investigate domain and deployed-site ownership",
          "description": "Have an authorized maintainer verify domain registration, DNS records, CDN configuration, deployment targets, and live response assets; remove any unauthorized mappings or scripts and rotate relevant credentials if compromise is confirmed.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.9,
          "effort": "cost/m"
        },
        {
          "title": "Use official package and repository channels",
          "description": "Advise users to use the SkiaSharp NuGet package page and the mono/SkiaSharp GitHub repository for packages, source, and releases until the domain is verified.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Investigate domain and deployed-site ownership",
      "recommendedReason": "This is the only proposal that can determine whether a compromise or impersonation exists and restore a trustworthy public site."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.88,
      "reason": "The report is potentially high impact and corroborated by the related domain report, but it requires authorized investigation of live domain and hosting controls that are not represented in this repository.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, documentation, and reliability labels.",
        "risk": "low",
        "confidence": 0.95,
        "labels": [
          "type/bug",
          "area/Docs",
          "tenet/reliability"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the earlier report of the same domain concern, #3638, for consolidated investigation.",
        "risk": "low",
        "confidence": 0.92,
        "linkedIssue": 3638
      }
    ]
  }
}
```

</details>
