# Issue Triage Report — #4706

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-22T04:18:12Z |
| Type | type/enhancement (0.94 (94%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | needs-investigation (0.88 (88%)) |

**Issue Summary:** Proposes replacing the pointer-and-size SKAbstractManagedWStream.OnWrite callback with ReadOnlySpan<byte> to eliminate per-write buffer rental and copying overhead.

**Analysis:** SKManagedWStream.OnWrite currently rents an array sized to the native write, copies the native buffer into it with Marshal.Copy, and then writes the array to the managed Stream. A span-based callback could expose the native buffer directly during the callback and remove that allocation and copy, but changing the protected internal abstract callback is an API compatibility decision for custom subclasses.

**Recommendations:** **needs-investigation** — The performance problem is confirmed by the current source, but implementation requires benchmarking and an API compatibility decision.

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

1. Create an SKManagedWStream around a writable .NET Stream.
2. Perform an operation that writes through the native Skia stream, such as SKDocument output.
3. Profile managed allocations and copying in SKManagedWStream.OnWrite.

**Environment:** No specific version, framework, operating system, or backend was provided; the request concerns the cross-platform managed stream callback API.

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4707 — Related request to expose Span-based callbacks for SKAbstractManagedStream read and peek operations.
- https://github.com/mono/SkiaSharp/issues/1509 — Earlier performance request about managed stream allocation and copying, addressed by PR #1510.
- https://github.com/mono/SkiaSharp/pull/1510 — Merged prior optimization for managed stream copying.

## Analysis

### Technical Summary

SKManagedWStream.OnWrite currently rents an array sized to the native write, copies the native buffer into it with Marshal.Copy, and then writes the array to the managed Stream. A span-based callback could expose the native buffer directly during the callback and remove that allocation and copy, but changing the protected internal abstract callback is an API compatibility decision for custom subclasses.

### Rationale

The report requests an improvement to an existing API and supplies a concrete implementation direction, so type/enhancement is more accurate than a new feature request. Source inspection confirms the allocation and Marshal.Copy path and shows that the callback boundary can construct a span, while the protected internal abstract signature creates compatibility risk for downstream subclasses. The request is cross-platform and should be investigated together with the related SKAbstractManagedStream proposal.

### Key Signals

- "there is huge overhead for renting a buffer and copy data over" — **issue body** (The request targets avoidable allocation and memory-copy costs in a hot callback path.)
- "This is a breaking change for any other ancestor of SKAbstractManagedWStream" — **issue body** (The proposed API shape requires an explicit compatibility and migration decision.)
- "Related to #4706" — **issue #4707 body** (The same span-based interop strategy is proposed for the managed read stream callbacks.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKAbstractManagedWStream.cs` | 61-66 | direct | The abstract managed write callback currently takes IntPtr buffer and IntPtr size, making every derived implementation responsible for interpreting an unmanaged byte range. |
| `binding/SkiaSharp/SKManagedWStream.cs` | 59-72 | direct | SKManagedWStream.OnWrite rents a byte array for the native size, uses Marshal.Copy when the native buffer is non-null, and writes the copied array to the underlying Stream. |
| `binding/SkiaSharp/DelegateProxies.wstream.cs` | 31-37 | direct | The native write proxy forwards the raw void* buffer and IntPtr size to OnWrite; this is the natural boundary for constructing a temporary ReadOnlySpan<byte> without another copy. |
| `binding/SkiaSharp/Util.cs` | 35-40 | related | The binding already contains internal unsafe helpers that map an IntPtr and length to Span<byte>/ReadOnlySpan<byte>, demonstrating an established pattern for this representation. |
| `tests/Tests/SkiaSharp/SKManagedWStreamTest.cs` | 68-111 | related | Existing tests verify byte and chunk writes through SKManagedWStream, but do not measure allocations or exercise custom SKAbstractManagedWStream subclasses. |

### Workarounds

- There is no current public no-copy workaround for custom SKAbstractManagedWStream implementations; SKManagedWStream currently performs the rental and copy internally.
- Applications can avoid frequent managed write callbacks by buffering output in a managed stream and performing fewer larger Skia write operations where their workload permits.

### Next Questions

- What allocation and throughput reduction does a ReadOnlySpan callback provide across supported target frameworks, especially netstandard2.0 and .NET Framework targets?
- Should the existing IntPtr callback remain as a compatibility shim while a new span-based virtual/abstract callback is introduced?
- Can the SKAbstractManagedStream read/peek proposal in #4707 share the same migration design?

### Resolution Proposals

**Hypothesis:** The managed write callback is a measurable allocation and interop bottleneck because it copies each native write into a newly rented managed array before forwarding it to Stream.

1. **Add a span-based managed stream callback with a compatibility migration path** — fix, confidence 0.82 (82%), cost/m
   - Introduce a ReadOnlySpan<byte>-based callback at the native proxy boundary, preserve or deprecate the existing IntPtr callback as needed for downstream subclasses, and add allocation/behavior regression coverage.
2. **Benchmark the existing callback and optimize without changing the abstract API** — investigation, confidence 0.72 (72%), cost/s
   - Measure the current rental and copy costs and investigate lower-risk internal optimizations, recognizing that custom subclasses would not receive a direct span without an API change.

**Recommended proposal:** Add a span-based managed stream callback with a compatibility migration path

**Why:** It addresses the reported allocation and copy overhead for both the built-in stream and custom subclasses, while explicitly accounting for the protected internal API compatibility risk. The related #4707 request should be designed consistently rather than independently.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.88 (88%) |
| Reason | The performance problem is confirmed by the current source, but implementation requires benchmarking and an API compatibility decision. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.96 (96%) | Apply enhancement, SkiaSharp, performance, allocation, interop, and compatibility labels. | labels=type/enhancement, area/SkiaSharp, tenet/performance, tenet/compatibility, perf/allocations, perf/interop |
| link-related | low | 0.98 (98%) | Link the companion Span-based managed read stream request. | linkedIssue=#4707 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4706,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-22T04:18:12Z",
    "currentLabels": [
      "type/feature-request"
    ]
  },
  "summary": "Proposes replacing the pointer-and-size SKAbstractManagedWStream.OnWrite callback with ReadOnlySpan<byte> to eliminate per-write buffer rental and copying overhead.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.94
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.98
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
      "stepsToReproduce": [
        "Create an SKManagedWStream around a writable .NET Stream.",
        "Perform an operation that writes through the native Skia stream, such as SKDocument output.",
        "Profile managed allocations and copying in SKManagedWStream.OnWrite."
      ],
      "environmentDetails": "No specific version, framework, operating system, or backend was provided; the request concerns the cross-platform managed stream callback API.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4707",
          "description": "Related request to expose Span-based callbacks for SKAbstractManagedStream read and peek operations."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1509",
          "description": "Earlier performance request about managed stream allocation and copying, addressed by PR #1510."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/1510",
          "description": "Merged prior optimization for managed stream copying."
        }
      ]
    }
  },
  "analysis": {
    "summary": "SKManagedWStream.OnWrite currently rents an array sized to the native write, copies the native buffer into it with Marshal.Copy, and then writes the array to the managed Stream. A span-based callback could expose the native buffer directly during the callback and remove that allocation and copy, but changing the protected internal abstract callback is an API compatibility decision for custom subclasses.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKAbstractManagedWStream.cs",
        "lines": "61-66",
        "finding": "The abstract managed write callback currently takes IntPtr buffer and IntPtr size, making every derived implementation responsible for interpreting an unmanaged byte range.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKManagedWStream.cs",
        "lines": "59-72",
        "finding": "SKManagedWStream.OnWrite rents a byte array for the native size, uses Marshal.Copy when the native buffer is non-null, and writes the copied array to the underlying Stream.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/DelegateProxies.wstream.cs",
        "lines": "31-37",
        "finding": "The native write proxy forwards the raw void* buffer and IntPtr size to OnWrite; this is the natural boundary for constructing a temporary ReadOnlySpan<byte> without another copy.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Util.cs",
        "lines": "35-40",
        "finding": "The binding already contains internal unsafe helpers that map an IntPtr and length to Span<byte>/ReadOnlySpan<byte>, demonstrating an established pattern for this representation.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKManagedWStreamTest.cs",
        "lines": "68-111",
        "finding": "Existing tests verify byte and chunk writes through SKManagedWStream, but do not measure allocations or exercise custom SKAbstractManagedWStream subclasses.",
        "relevance": "related"
      }
    ],
    "keySignals": [
      {
        "text": "there is huge overhead for renting a buffer and copy data over",
        "source": "issue body",
        "interpretation": "The request targets avoidable allocation and memory-copy costs in a hot callback path."
      },
      {
        "text": "This is a breaking change for any other ancestor of SKAbstractManagedWStream",
        "source": "issue body",
        "interpretation": "The proposed API shape requires an explicit compatibility and migration decision."
      },
      {
        "text": "Related to #4706",
        "source": "issue #4707 body",
        "interpretation": "The same span-based interop strategy is proposed for the managed read stream callbacks."
      }
    ],
    "rationale": "The report requests an improvement to an existing API and supplies a concrete implementation direction, so type/enhancement is more accurate than a new feature request. Source inspection confirms the allocation and Marshal.Copy path and shows that the callback boundary can construct a span, while the protected internal abstract signature creates compatibility risk for downstream subclasses. The request is cross-platform and should be investigated together with the related SKAbstractManagedStream proposal.",
    "workarounds": [
      "There is no current public no-copy workaround for custom SKAbstractManagedWStream implementations; SKManagedWStream currently performs the rental and copy internally.",
      "Applications can avoid frequent managed write callbacks by buffering output in a managed stream and performing fewer larger Skia write operations where their workload permits."
    ],
    "nextQuestions": [
      "What allocation and throughput reduction does a ReadOnlySpan callback provide across supported target frameworks, especially netstandard2.0 and .NET Framework targets?",
      "Should the existing IntPtr callback remain as a compatibility shim while a new span-based virtual/abstract callback is introduced?",
      "Can the SKAbstractManagedStream read/peek proposal in #4707 share the same migration design?"
    ],
    "resolution": {
      "hypothesis": "The managed write callback is a measurable allocation and interop bottleneck because it copies each native write into a newly rented managed array before forwarding it to Stream.",
      "proposals": [
        {
          "title": "Add a span-based managed stream callback with a compatibility migration path",
          "description": "Introduce a ReadOnlySpan<byte>-based callback at the native proxy boundary, preserve or deprecate the existing IntPtr callback as needed for downstream subclasses, and add allocation/behavior regression coverage.",
          "category": "fix",
          "confidence": 0.82,
          "effort": "cost/m"
        },
        {
          "title": "Benchmark the existing callback and optimize without changing the abstract API",
          "description": "Measure the current rental and copy costs and investigate lower-risk internal optimizations, recognizing that custom subclasses would not receive a direct span without an API change.",
          "category": "investigation",
          "confidence": 0.72,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Add a span-based managed stream callback with a compatibility migration path",
      "recommendedReason": "It addresses the reported allocation and copy overhead for both the built-in stream and custom subclasses, while explicitly accounting for the protected internal API compatibility risk. The related #4707 request should be designed consistently rather than independently."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.88,
      "reason": "The performance problem is confirmed by the current source, but implementation requires benchmarking and an API compatibility decision.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply enhancement, SkiaSharp, performance, allocation, interop, and compatibility labels.",
        "risk": "low",
        "confidence": 0.96,
        "labels": [
          "type/enhancement",
          "area/SkiaSharp",
          "tenet/performance",
          "tenet/compatibility",
          "perf/allocations",
          "perf/interop"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the companion Span-based managed read stream request.",
        "risk": "low",
        "confidence": 0.98,
        "linkedIssue": 4707
      }
    ]
  }
}
```

</details>
