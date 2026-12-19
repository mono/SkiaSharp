# Writing Summaries & Building the Report

The preparation command writes `raw-results.json` with the mechanical evidence.
Write human-readable annotations only; the finalizer assembles and validates the report.

## Step 1 — Write Summaries

For **every** item in `added`, `removed`, and `changed` across all four sections
(`upstreamIntegrity`, `interopIntegrity`, `depsAudit`, `companionPr`), add a `summary` field.

### Rules

- **Factual only** — describe what the change does, not whether it's good or bad
- **No per-item PASS/FAIL** — all items need human review
- **Read the actual diff** — summaries based on file names alone are useless

### Upstream Integrity Summaries

Note WHY this file was modified. Common reasons:
- API change (function signature, return type, namespace move)
- Build fix (GN config, includes, platform guards)
- Security patch (overflow fix, bounds check)
- Merge artifact (whitespace, comment, no functional change)

Example: `"SkBitmap::getSubset() return type changed from SkIRect to SkRect — C API callers may need updating"`

### Interop Integrity Summaries

Describe what C API function/type was changed:
- New function added (`sk_surface_draw_with_sampling`)
- Function removed (typeface factory methods)
- Signature changed (parameter added/removed/retyped)
- Type/enum changed (new values, renamed members)

Example: `"Added sk_default_fontmgr.cpp/h — new platform singleton replacing removed SkFontMgr::RefDefault()"`

### DEPS Audit Summaries

Note what the dependency is and what changed:
- Version bump (security fix? feature update?)
- New dependency (why was it added?)
- URL change (mirror move? fork switch?)

Example: `"libpng bumped from 1.6.40 to 1.6.43 — includes fixes for CVE-2024-31497"`

### Verifying Removed Patches

For every **removed** item in `upstreamIntegrity`, you MUST verify WHY the patch was
dropped. Inspect upstream at the pinned commit in `meta.shas.upstream`, not the moving branch.

**For each removed patch:**

1. Read the old fork diff (in raw-results.json) to understand what the patch did
2. Identify the key change (function added, constant changed, ifdef added, etc.)
3. Check the new upstream version of the file:
   ```bash
   git -C externals/skia show {upstream_sha}:{file_path}
   ```
   Pipe through `grep` or `head` for large files — search for the specific
   function, constant, or pattern from the old patch.
4. State what you found as evidence in the summary

**Resolution categories:**

| Resolution | Evidence needed |
|-----------|----------------|
| Upstream resolved | Show the specific upstream line/value that addresses the fork's concern |
| Replaced by interop | Point to the new interop file that handles this |
| API removed upstream | Show that the patched API no longer exists in upstream |
| Unverified | Could not determine — flag for human reviewer |

**Examples:**

- ✅ `"Fork patch increased buffer limit from 16 to 128. Patch correctly dropped — new upstream sets limit to 65536 (verified at line N), which exceeds the fork's requirement."`
- ✅ `"Fork patch added FooClass::BarMethod(). Dropped — upstream removed FooClass entirely; functionality moved to C API shim layer (see src/c/sk_foo.cpp)."`
- ❌ `"This is handled differently in the new upstream or was deemed unnecessary."` — NEVER write this. Verify or say "unverified".

**The same principle applies to changed patches:** if a patch changed, check upstream to
understand whether the change was forced by an upstream API change vs. a deliberate fork modification.

### Companion PR Summaries

For each file in the companion PR's `added` and `changed` arrays, describe what the C# code does:
- New wrapper (what API it exposes, what Skia function it wraps)
- Changed wrapper (what was modified and why — e.g., new overload, updated disposal pattern)
- Test file (what API/behavior is being tested)
- Build/config change (what target/platform is affected)

Use `relatedFiles` to cross-link to the corresponding interop files. This enables
one-click navigation between a C# wrapper and its C API implementation.

Example: `"New SKFoo wrapper — factory method FromData() wrapping sk_foo_new_from_data(). Validates data parameter, returns null on native failure."`

## Step 2 — Write the review annotations

### Required fields

Every section needs:
- `summary` — brief overview of the section (50+ chars)
- `recommendations` — actionable items specific to that section. Use `[]` when
  there are no additional actions beyond reviewing the evidence, regardless of
  status; the status and findings still identify work that needs human review.

Top level needs:
- `summary` — executive summary for 30-second comprehension
- `recommendations` — top-level action items. Use `[]` when there is no
  actionable follow-up beyond reviewing the findings.
- `riskAssessment` — see risk rules below

### Risk Assessment

| Condition | Risk |
|-----------|------|
| `generatedFiles.status == FAIL` | HIGH |
| `upstreamIntegrity.status == REVIEW_REQUIRED` | HIGH |
| `interopIntegrity.status == REVIEW_REQUIRED` | MEDIUM |
| `depsAudit.status == REVIEW_REQUIRED` | MEDIUM |
| All sections PASS, including `companionPr` | LOW |

These are minimums: escalate when the evidence warrants it, for example a breaking change in
`companionPr`, and explain why in `summary`.

Highest wins (e.g., if upstream is REVIEW_REQUIRED and deps is REVIEW_REQUIRED → HIGH).

### Cross-link related files

Key the annotations by the original evidence item path (dependency name for DEPS).
For source files, add `relatedFiles` when the change has connections to other files:

```json
{
  "include/core/SkFontMgr.h": {
    "summary": "Fork patch added MakeDefault(). Patch dropped — C API now uses sk_create_default_fontmgr().",
    "relatedFiles": [
      { "path": "src/c/sk_default_fontmgr.cpp", "relationship": "replaced by" }
    ]
  }
}
```

Common patterns:
- **Removed upstream patch → new interop file**: Use `"replaced by"` on the removed item, `"replaces"` on the added item
- **Header + implementation pair**: Use `"header"` / `"implementation"`
- **Interop file → companion PR C# wrapper**: Link to the binding file path

This enables one-click navigation in the HTML viewer between related changes.

The finalizer transfers revision metadata, check statuses, item identities, and
full diff strings from the evidence. Do not copy these into the annotations.
