# Issue Triage Report — #5490

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-25T04:19:39Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/libSkiaSharp.native (0.97 (97%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** On Windows 11 x64 with SkiaSharp 4.153.1, SKDocument.CreatePdf produces invalid cross-reference offsets when the output PDF exceeds 2 GiB, causing strict readers such as qpdf to reject the file.

**Analysis:** The issue is a real native PDF serialization defect, not a managed wrapper error. SKDocument.CreatePdf only validates the stream and calls sk_document_create_pdf_from_stream; the reported overflow is therefore in the bundled Skia PDF backend. The cited SkPDFOffsetMap int storage and SkToInt conversion would wrap offsets above the signed 32-bit range, corrupting xref entries and startxref while allowing writing to complete.

**Recommendations:** **needs-investigation** — The bug is well reproduced and root cause is plausibly identified upstream, but the upstream fix and the SkiaSharp milestone containing it still need verification.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/libSkiaSharp.native |
| Platforms | — |
| Backends | backend/PDF |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Create a PDF with SKDocument.CreatePdf and a FileStream.
2. Add distinct large JPEG images to pages until the file exceeds 2 GiB.
3. Read the tail of the file and compare the actual xref location with the value following startxref.
4. Open or validate the result with a strict PDF reader such as qpdf.

**Environment:** Windows 11 x64; SkiaSharp 4.153.1; no device required.

**Related issues:** #2260

**Repository links:**
- https://issues.skia.org/issues/578762087 — Upstream Skia report referenced by the reporter for the PDF offset overflow.

**Code snippets:**

```csharp
The issue includes a standalone dotnet run reproducer using SkiaSharp 4.153.1, 108 pages of approximately 22 MB noise JPEGs, and a 2,400,000,000-byte target.
```

```csharp
Observed output: file size 2,419,784,369 bytes; actual xref offset 2,419,775,843; startxref value 18446744071834360163.
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | wrong-output |
| Error message | qpdf exits with overflow/underflow converting 18446744071834360163 to a 64-bit integer. |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.153.1 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current managed SKDocument implementation delegates PDF creation to the native Skia PDF backend, and no SkiaSharp-side workaround or fix is present in the inspected source. |

## Analysis

### Technical Summary

The issue is a real native PDF serialization defect, not a managed wrapper error. SKDocument.CreatePdf only validates the stream and calls sk_document_create_pdf_from_stream; the reported overflow is therefore in the bundled Skia PDF backend. The cited SkPDFOffsetMap int storage and SkToInt conversion would wrap offsets above the signed 32-bit range, corrupting xref entries and startxref while allowing writing to complete.

### Rationale

The issue provides a deterministic standalone reproducer, exact offset comparison, and an independent strict-reader failure, so it is a bug with complete reproduction quality. The affected code path is the native libSkiaSharp PDF backend rather than the C# binding, and the defect compromises document validity for unusually large PDFs; medium severity reflects the narrow size threshold and available mitigation. There is no evidence that the issue is fixed in the current repository snapshot, so it should remain open for upstream tracking and a future Skia update.

### Key Signals

- "startxref says 18446744071834360163 while the xref table is at 2,419,775,843" — **issue body** (The serialized offset is wrapped rather than the actual file position.)
- "qpdf exits with overflow/underflow converting the wrapped value" — **issue body** (An independent strict reader rejects the generated PDF.)
- "SKDocument.CreatePdf(Stream) creates an SKManagedWStream and calls sk_document_create_pdf_from_stream" — **binding/SkiaSharp/SKDocument.cs:215-234** (The managed binding is a pass-through and cannot correct native xref offsets.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKDocument.cs` | 215-234 | direct | The Stream overload validates the managed stream, wraps it in SKManagedWStream, and forwards it to the native sk_document_create_pdf_from_stream factory without PDF serialization logic. |
| `binding/SkiaSharp/SKDocument.cs` | 297-333 | related | The metadata overload follows the same native delegation pattern, so metadata does not provide a separate managed path that could avoid the offset bug. |
| `tests/Tests/SkiaSharp/SKDocumentTest.cs` | 64-105 | context | Existing PDF tests cover creation, metadata, and non-empty output at small sizes, but do not exercise multi-gigabyte xref offsets or strict-reader validation. |

**Error fingerprint:** `SKDocument-CreatePdf-xref-offset-int-overflow-over-2GiB`

### Workarounds

- Keep each generated PDF below the 2 GiB threshold by splitting a large document into multiple files.
- Use a PDF writer with 64-bit object-offset support for documents that must exceed 2 GiB.

### Next Questions

- Has upstream issue 578762087 landed in Skia, and if so which commit or milestone contains the fix?
- Does the fix require a native Skia update only, or also changes to PDF tests and generated bindings?
- Should SkiaSharp fail explicitly before the threshold when a fixed upstream backend is unavailable?

### Resolution Proposals

**Hypothesis:** The native Skia PDF backend stores object offsets in 32-bit integers and converts large offsets with SkToInt, wrapping values past the signed 32-bit range before writing xref entries and startxref.

1. **Track and consume the upstream Skia PDF offset fix** — fix, confidence 0.90 (90%), cost/l, validated=untested
   - Confirm the upstream fix for issue 578762087, update the Skia fork to a milestone containing it, and add a large-offset regression test or upstream test coverage before closing this issue.
2. **Split PDFs below the offset limit** — workaround, confidence 0.88 (88%), cost/s, validated=untested
   - As an immediate application-level mitigation, generate multiple PDF documents rather than allowing a single SKDocument output to cross the affected size threshold.

**Recommended proposal:** Track and consume the upstream Skia PDF offset fix

**Why:** The inspected C# binding has no independent serialization layer to patch; the root cause is explicitly identified in Skia's PDF backend, so the durable fix must land in the native dependency and then be picked up by SkiaSharp.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The bug is well reproduced and root cause is plausibly identified upstream, but the upstream fix and the SkiaSharp milestone containing it still need verification. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the native PDF bug classification and mark the issue triaged. | labels=type/bug, area/libSkiaSharp.native, backend/PDF, tenet/reliability, triage/triaged |
| add-comment | high | 0.90 (90%) | Share the upstream-root-cause assessment and the split-document workaround after maintainer review. | — |

**Comment draft for `add-comment`:**

```markdown
Thanks for the deterministic large-file reproducer. The managed SKDocument.CreatePdf path delegates directly to the native Skia PDF backend, so this appears to be the upstream offset-width issue you linked rather than a SkiaSharp wrapper problem. Until a Skia fix is available, splitting output below the affected size is the practical workaround.
```

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5490,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-25T04:19:39Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows 11 x64 with SkiaSharp 4.153.1, SKDocument.CreatePdf produces invalid cross-reference offsets when the output PDF exceeds 2 GiB, causing strict readers such as qpdf to reject the file.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.97
    },
    "backends": [
      "backend/PDF"
    ],
    "tenets": [
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "wrong-output",
      "errorMessage": "qpdf exits with overflow/underflow converting 18446744071834360163 to a 64-bit integer.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a PDF with SKDocument.CreatePdf and a FileStream.",
        "Add distinct large JPEG images to pages until the file exceeds 2 GiB.",
        "Read the tail of the file and compare the actual xref location with the value following startxref.",
        "Open or validate the result with a strict PDF reader such as qpdf."
      ],
      "codeSnippets": [
        "The issue includes a standalone dotnet run reproducer using SkiaSharp 4.153.1, 108 pages of approximately 22 MB noise JPEGs, and a 2,400,000,000-byte target.",
        "Observed output: file size 2,419,784,369 bytes; actual xref offset 2,419,775,843; startxref value 18446744071834360163."
      ],
      "environmentDetails": "Windows 11 x64; SkiaSharp 4.153.1; no device required.",
      "relatedIssues": [
        2260
      ],
      "repoLinks": [
        {
          "url": "https://issues.skia.org/issues/578762087",
          "description": "Upstream Skia report referenced by the reporter for the PDF offset overflow."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.153.1"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current managed SKDocument implementation delegates PDF creation to the native Skia PDF backend, and no SkiaSharp-side workaround or fix is present in the inspected source."
    }
  },
  "analysis": {
    "summary": "The issue is a real native PDF serialization defect, not a managed wrapper error. SKDocument.CreatePdf only validates the stream and calls sk_document_create_pdf_from_stream; the reported overflow is therefore in the bundled Skia PDF backend. The cited SkPDFOffsetMap int storage and SkToInt conversion would wrap offsets above the signed 32-bit range, corrupting xref entries and startxref while allowing writing to complete.",
    "rationale": "The issue provides a deterministic standalone reproducer, exact offset comparison, and an independent strict-reader failure, so it is a bug with complete reproduction quality. The affected code path is the native libSkiaSharp PDF backend rather than the C# binding, and the defect compromises document validity for unusually large PDFs; medium severity reflects the narrow size threshold and available mitigation. There is no evidence that the issue is fixed in the current repository snapshot, so it should remain open for upstream tracking and a future Skia update.",
    "keySignals": [
      {
        "text": "startxref says 18446744071834360163 while the xref table is at 2,419,775,843",
        "source": "issue body",
        "interpretation": "The serialized offset is wrapped rather than the actual file position."
      },
      {
        "text": "qpdf exits with overflow/underflow converting the wrapped value",
        "source": "issue body",
        "interpretation": "An independent strict reader rejects the generated PDF."
      },
      {
        "text": "SKDocument.CreatePdf(Stream) creates an SKManagedWStream and calls sk_document_create_pdf_from_stream",
        "source": "binding/SkiaSharp/SKDocument.cs:215-234",
        "interpretation": "The managed binding is a pass-through and cannot correct native xref offsets."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKDocument.cs",
        "lines": "215-234",
        "finding": "The Stream overload validates the managed stream, wraps it in SKManagedWStream, and forwards it to the native sk_document_create_pdf_from_stream factory without PDF serialization logic.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKDocument.cs",
        "lines": "297-333",
        "finding": "The metadata overload follows the same native delegation pattern, so metadata does not provide a separate managed path that could avoid the offset bug.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKDocumentTest.cs",
        "lines": "64-105",
        "finding": "Existing PDF tests cover creation, metadata, and non-empty output at small sizes, but do not exercise multi-gigabyte xref offsets or strict-reader validation.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Keep each generated PDF below the 2 GiB threshold by splitting a large document into multiple files.",
      "Use a PDF writer with 64-bit object-offset support for documents that must exceed 2 GiB."
    ],
    "nextQuestions": [
      "Has upstream issue 578762087 landed in Skia, and if so which commit or milestone contains the fix?",
      "Does the fix require a native Skia update only, or also changes to PDF tests and generated bindings?",
      "Should SkiaSharp fail explicitly before the threshold when a fixed upstream backend is unavailable?"
    ],
    "errorFingerprint": "SKDocument-CreatePdf-xref-offset-int-overflow-over-2GiB",
    "resolution": {
      "hypothesis": "The native Skia PDF backend stores object offsets in 32-bit integers and converts large offsets with SkToInt, wrapping values past the signed 32-bit range before writing xref entries and startxref.",
      "proposals": [
        {
          "title": "Track and consume the upstream Skia PDF offset fix",
          "description": "Confirm the upstream fix for issue 578762087, update the Skia fork to a milestone containing it, and add a large-offset regression test or upstream test coverage before closing this issue.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.9,
          "effort": "cost/l"
        },
        {
          "title": "Split PDFs below the offset limit",
          "description": "As an immediate application-level mitigation, generate multiple PDF documents rather than allowing a single SKDocument output to cross the affected size threshold.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Track and consume the upstream Skia PDF offset fix",
      "recommendedReason": "The inspected C# binding has no independent serialization layer to patch; the root cause is explicitly identified in Skia's PDF backend, so the durable fix must land in the native dependency and then be picked up by SkiaSharp."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The bug is well reproduced and root cause is plausibly identified upstream, but the upstream fix and the SkiaSharp milestone containing it still need verification.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the native PDF bug classification and mark the issue triaged.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "backend/PDF",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "add-comment",
        "description": "Share the upstream-root-cause assessment and the split-document workaround after maintainer review.",
        "risk": "high",
        "confidence": 0.9,
        "comment": "Thanks for the deterministic large-file reproducer. The managed SKDocument.CreatePdf path delegates directly to the native Skia PDF backend, so this appears to be the upstream offset-width issue you linked rather than a SkiaSharp wrapper problem. Until a Skia fix is available, splitting output below the affected size is the practical workaround."
      }
    ]
  }
}
```

</details>
