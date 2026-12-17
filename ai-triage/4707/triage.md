# Issue Triage Report — #4707

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-23T04:19:54Z |
| Type | type/enhancement (0.90 (90%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | needs-investigation (0.90 (90%)) |

**Issue Summary:** The reporter requests replacing SKAbstractManagedStream read and peek callbacks that use native buffer and size IntPtr parameters with Span<byte> callbacks to reduce copying and allocation overhead.

**Analysis:** The current managed stream read path exposes native memory as an IntPtr and size pair. SKManagedStream then rents a managed byte array, reads into it, and copies the read bytes into the native destination; Span-based callbacks could remove that intermediate copy, but changing the abstract protected-internal signatures would affect existing derived stream implementations and requires a compatibility and target-framework design.

**Recommendations:** **needs-investigation** — The requested optimization maps to a real extra buffer and copy in the current implementation, but it changes an abstract callback contract and lacks benchmark data or a compatibility plan.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/enhancement |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance, tenet/compatibility |
| Perf | perf/allocations, perf/interop |
| Partner | — |
| Current labels | type/feature-request |

## Evidence

### Reproduction

**Environment:** No platform or target framework is specified; the proposed callback and managed stream implementation are cross-platform.

**Related issues:** #4706, #1509, #1962

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4706 — Related proposal to use ReadOnlySpan<byte> for SKAbstractManagedWStream writes.
- https://github.com/mono/SkiaSharp/issues/1509 — Earlier request about allocation overhead in SKManagedStream.OnReadManagedStream; closed by PR #1510.
- https://github.com/mono/SkiaSharp/pull/1510 — Merged prior stream-copy allocation optimization.
- https://github.com/mono/SkiaSharp/issues/1962 — Related open issue documenting stream read behavior and compatibility concerns.

**Code snippets:**

```csharp
The issue proposes protected internal abstract int OnRead(Span<byte> buffer) and OnPeek(Span<byte> buffer) replacements for the current IntPtr buffer/size callbacks.
```

```csharp
The issue states that changing the abstract callbacks is breaking for existing SKAbstractManagedStream ancestors.
```

## Analysis

### Technical Summary

The current managed stream read path exposes native memory as an IntPtr and size pair. SKManagedStream then rents a managed byte array, reads into it, and copies the read bytes into the native destination; Span-based callbacks could remove that intermediate copy, but changing the abstract protected-internal signatures would affect existing derived stream implementations and requires a compatibility and target-framework design.

### Rationale

This is an enhancement rather than a defect report: the reporter requests a new interop and allocation strategy and provides no failing behavior, platform, or reproducible benchmark. The requested area is core SkiaSharp because SKAbstractManagedStream, DelegateProxies, SKManagedStream, and derived stream types all participate in the change. Performance and compatibility labels apply because the stated goal is eliminating buffer allocation/copy overhead and the reporter identifies an override-breaking API change.

### Key Signals

- "Use Span instead of buffer, size nint pair in SKAbstractManagedStream" — **issue title** (The request targets interop and allocation overhead, not incorrect output or a crash.)
- "This is a breaking change for any other ancestor of SKAbstractManagedStream." — **issue body** (Compatibility review is required before changing the abstract callback contract.)
- "Right now in SKAbstractManagedStream method have the following declarations: protected internal abstract IntPtr OnRead (nint buffer, nint size)" — **issue body** (The requested API corresponds directly to the current source declaration.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKAbstractManagedStream.cs` | 67-80 | direct | SKAbstractManagedStream currently requires derived classes to implement abstract OnRead(IntPtr buffer, IntPtr size) and OnPeek(IntPtr buffer, IntPtr size) callbacks. |
| `binding/SkiaSharp/DelegateProxies.stream.cs` | 65-80 | direct | The native read and peek proxy implementations pass the native void* buffer and IntPtr size directly to the abstract managed callbacks without a managed Span adapter. |
| `binding/SkiaSharp/SKManagedStream.cs` | 123-171 | direct | SKManagedStream.OnReadManagedStream rents a managed byte array, reads into it, and copies the read span into the native destination; OnRead and OnPeek both use this path. |
| `binding/SkiaSharp/SKFrontBufferedManagedStream.cs` | 88-170 | direct | SKFrontBufferedManagedStream is another in-repository derived implementation of the IntPtr-based read and peek callbacks, demonstrating that the API change affects more than SKManagedStream. |
| `tests/Tests/SkiaSharp/ManagedStream.cs` | 5-10 | related | The test suite includes a derived ManagedStream fixture implementing both IntPtr callback overrides, so tests and downstream subclasses would need migration if the abstract contract changes. |
| `binding/SkiaSharp/SKData.cs` | 440-456 | context | The repository already gates Span-based Stream APIs by target framework, indicating that any Span callback design must account for the library's older target frameworks. |

### Workarounds

- Derived implementations can continue using the existing IntPtr callback contract and perform their own unsafe or Marshal-based copy until a compatible API design is selected.
- Applications that do not need a custom managed callback can prefer native-backed stream types such as SKMemoryStream where applicable, avoiding this managed callback path.

### Next Questions

- What measured allocation, copy, and throughput improvement does the Span callback provide across supported target frameworks?
- Should the existing IntPtr callbacks remain as obsolete virtual compatibility shims while new Span overloads are added, rather than replacing abstract members?
- How should OnPeek represent a writable destination while preserving the callback's existing return-count and stream-position semantics?

### Resolution Proposals

**Hypothesis:** The current callback contract imposes an avoidable managed-array allocation or pooled-buffer usage and an additional copy for SKManagedStream reads; a Span-based callback could expose the native destination directly, subject to API compatibility and target-framework constraints.

1. **Design a compatible Span-based callback API** — investigation, confidence 0.88 (88%), cost/m, validated=untested
   - Investigate adding Span-based callback members while preserving existing derived implementations through a carefully designed compatibility shim or parallel API. Include target-framework guards and migration documentation.
2. **Measure and optimize the existing managed stream path** — investigation, confidence 0.86 (86%), cost/s, validated=untested
   - Add a representative benchmark for managed stream reads and compare the current pooled-buffer copy path with a Span-based implementation before committing to a public callback change.

**Recommended proposal:** Design a compatible Span-based callback API

**Why:** The performance rationale is plausible and matches the current source path, but the requested abstract signature replacement is explicitly breaking and needs API-design and target-framework review before implementation.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.90 (90%) |
| Reason | The requested optimization maps to a real extra buffer and copy in the current implementation, but it changes an abstract callback contract and lacks benchmark data or a compatibility plan. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.96 (96%) | Apply enhancement, SkiaSharp, performance, allocation, interop, and compatibility labels, plus triage/triaged. | labels=type/enhancement, area/SkiaSharp, tenet/performance, tenet/compatibility, perf/allocations, perf/interop, triage/triaged |
| link-related | low | 0.99 (99%) | Link the companion managed write callback Span proposal. | linkedIssue=#4706 |
| link-related | low | 0.90 (90%) | Link the earlier managed stream allocation optimization request. | linkedIssue=#1509 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4707,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-23T04:19:54Z",
    "currentLabels": [
      "type/feature-request"
    ]
  },
  "summary": "The reporter requests replacing SKAbstractManagedStream read and peek callbacks that use native buffer and size IntPtr parameters with Span<byte> callbacks to reduce copying and allocation overhead.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.9
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/performance",
      "tenet/compatibility"
    ],
    "perf": [
      "perf/allocations",
      "perf/interop"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "codeSnippets": [
        "The issue proposes protected internal abstract int OnRead(Span<byte> buffer) and OnPeek(Span<byte> buffer) replacements for the current IntPtr buffer/size callbacks.",
        "The issue states that changing the abstract callbacks is breaking for existing SKAbstractManagedStream ancestors."
      ],
      "environmentDetails": "No platform or target framework is specified; the proposed callback and managed stream implementation are cross-platform.",
      "relatedIssues": [
        4706,
        1509,
        1962
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4706",
          "description": "Related proposal to use ReadOnlySpan<byte> for SKAbstractManagedWStream writes."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1509",
          "description": "Earlier request about allocation overhead in SKManagedStream.OnReadManagedStream; closed by PR #1510."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/1510",
          "description": "Merged prior stream-copy allocation optimization."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1962",
          "description": "Related open issue documenting stream read behavior and compatibility concerns."
        }
      ]
    }
  },
  "analysis": {
    "summary": "The current managed stream read path exposes native memory as an IntPtr and size pair. SKManagedStream then rents a managed byte array, reads into it, and copies the read bytes into the native destination; Span-based callbacks could remove that intermediate copy, but changing the abstract protected-internal signatures would affect existing derived stream implementations and requires a compatibility and target-framework design.",
    "rationale": "This is an enhancement rather than a defect report: the reporter requests a new interop and allocation strategy and provides no failing behavior, platform, or reproducible benchmark. The requested area is core SkiaSharp because SKAbstractManagedStream, DelegateProxies, SKManagedStream, and derived stream types all participate in the change. Performance and compatibility labels apply because the stated goal is eliminating buffer allocation/copy overhead and the reporter identifies an override-breaking API change.",
    "keySignals": [
      {
        "text": "Use Span instead of buffer, size nint pair in SKAbstractManagedStream",
        "source": "issue title",
        "interpretation": "The request targets interop and allocation overhead, not incorrect output or a crash."
      },
      {
        "text": "This is a breaking change for any other ancestor of SKAbstractManagedStream.",
        "source": "issue body",
        "interpretation": "Compatibility review is required before changing the abstract callback contract."
      },
      {
        "text": "Right now in SKAbstractManagedStream method have the following declarations: protected internal abstract IntPtr OnRead (nint buffer, nint size)",
        "source": "issue body",
        "interpretation": "The requested API corresponds directly to the current source declaration."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKAbstractManagedStream.cs",
        "lines": "67-80",
        "finding": "SKAbstractManagedStream currently requires derived classes to implement abstract OnRead(IntPtr buffer, IntPtr size) and OnPeek(IntPtr buffer, IntPtr size) callbacks.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/DelegateProxies.stream.cs",
        "lines": "65-80",
        "finding": "The native read and peek proxy implementations pass the native void* buffer and IntPtr size directly to the abstract managed callbacks without a managed Span adapter.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKManagedStream.cs",
        "lines": "123-171",
        "finding": "SKManagedStream.OnReadManagedStream rents a managed byte array, reads into it, and copies the read span into the native destination; OnRead and OnPeek both use this path.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKFrontBufferedManagedStream.cs",
        "lines": "88-170",
        "finding": "SKFrontBufferedManagedStream is another in-repository derived implementation of the IntPtr-based read and peek callbacks, demonstrating that the API change affects more than SKManagedStream.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/ManagedStream.cs",
        "lines": "5-10",
        "finding": "The test suite includes a derived ManagedStream fixture implementing both IntPtr callback overrides, so tests and downstream subclasses would need migration if the abstract contract changes.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/SKData.cs",
        "lines": "440-456",
        "finding": "The repository already gates Span-based Stream APIs by target framework, indicating that any Span callback design must account for the library's older target frameworks.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Derived implementations can continue using the existing IntPtr callback contract and perform their own unsafe or Marshal-based copy until a compatible API design is selected.",
      "Applications that do not need a custom managed callback can prefer native-backed stream types such as SKMemoryStream where applicable, avoiding this managed callback path."
    ],
    "nextQuestions": [
      "What measured allocation, copy, and throughput improvement does the Span callback provide across supported target frameworks?",
      "Should the existing IntPtr callbacks remain as obsolete virtual compatibility shims while new Span overloads are added, rather than replacing abstract members?",
      "How should OnPeek represent a writable destination while preserving the callback's existing return-count and stream-position semantics?"
    ],
    "resolution": {
      "hypothesis": "The current callback contract imposes an avoidable managed-array allocation or pooled-buffer usage and an additional copy for SKManagedStream reads; a Span-based callback could expose the native destination directly, subject to API compatibility and target-framework constraints.",
      "proposals": [
        {
          "title": "Design a compatible Span-based callback API",
          "description": "Investigate adding Span-based callback members while preserving existing derived implementations through a carefully designed compatibility shim or parallel API. Include target-framework guards and migration documentation.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Measure and optimize the existing managed stream path",
          "description": "Add a representative benchmark for managed stream reads and compare the current pooled-buffer copy path with a Span-based implementation before committing to a public callback change.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.86,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Design a compatible Span-based callback API",
      "recommendedReason": "The performance rationale is plausible and matches the current source path, but the requested abstract signature replacement is explicitly breaking and needs API-design and target-framework review before implementation."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.9,
      "reason": "The requested optimization maps to a real extra buffer and copy in the current implementation, but it changes an abstract callback contract and lacks benchmark data or a compatibility plan.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply enhancement, SkiaSharp, performance, allocation, interop, and compatibility labels, plus triage/triaged.",
        "risk": "low",
        "confidence": 0.96,
        "labels": [
          "type/enhancement",
          "area/SkiaSharp",
          "tenet/performance",
          "tenet/compatibility",
          "perf/allocations",
          "perf/interop",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the companion managed write callback Span proposal.",
        "risk": "low",
        "confidence": 0.99,
        "linkedIssue": 4706
      },
      {
        "type": "link-related",
        "description": "Link the earlier managed stream allocation optimization request.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 1509
      }
    ]
  }
}
```

</details>
