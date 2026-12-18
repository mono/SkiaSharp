# C# Companion PR Review

The orchestrator mechanically generates the `companionPr` section in `raw-results.json`
with file lists, diffs, and categories (added/removed/changed). Your job is to:
1. Add a `summary` to each file item (same as upstream/interop summaries)
2. Review the diffs for correctness (see checklist below)
3. Add `relatedFiles` cross-links to interop files where applicable

## What to Ignore

- **Generator-owned declaration and interop changes in `*.generated.cs`** under
  `binding/<project>/Generated/`, which the generator check verifies — unless the
  diff changes source-controlled `///` documentation trivia, which
  `check_companion.py` includes for review. Generated-looking files anywhere else
  are reviewed like any other file.
- Never ignore deletions: a removed public wrapper or test is an ABI or coverage
  regression until the summary explains it
- **Whitespace-only changes** — not worth reviewing
- **Comment-only changes** — unless they change `///` XML documentation or
  document a behavioral change

## What to Review

### 1. New or Changed C# Wrappers

Files in `binding/SkiaSharp/` (excluding generated). Check:
- **Null handling** — factory methods return `null` on failure, constructors throw
- **Parameter validation** — `ArgumentNullException` before P/Invoke calls
- **Disposal patterns** — `SKObject.GetObject()` for owned objects, `owns: false` for borrowed
- **Same-instance returns** — methods like `Subset()`, `ToRasterImage()` may return `this`
  ```csharp
  // ✅ Required pattern for same-instance returns
  var result = source.Subset(bounds);
  if (result != source)
      source.Dispose();
  ```

### 2. ABI Compatibility

SkiaSharp maintains stable ABI. Flag any:
- Modified existing method signatures (parameters, return types)
- Removed public APIs (use `[Obsolete]` instead)
- Default parameters in public APIs (use overloads instead)

### 3. New API Overloads

New overloads are safe and expected. Verify:
- They delegate to existing methods (not duplicate logic)
- Parameter names follow existing conventions (`camelCase`)
- `SK` prefix on new types/enums

### 4. Platform-Specific Changes

Skia updates often change platform behavior. Check:
- Font manager changes (platform-specific singletons)
- GPU context factory changes (namespace moves, new parameters)
- Build configuration changes (`*.targets`, `*.props`)

### 5. Test Coverage

Check `tests/Tests/` for:
- New tests covering new APIs
- Updated tests reflecting changed behavior
- No newly skipped tests. GPU coverage is defined by the existing host/platform
  `GpuPolicy`; missing hardware or a failed bring-up for a required backend is a failure.
  Flag any PR that adds or expands a skip instead of fixing the environment or backend.

## Output Format

Annotate the prepared `companionPr` evidence using the same path-keyed structure
as upstream/interop integrity sections:

```json
{
  "companionPr": {
    "summary": "Brief overview of C# changes...",
    "recommendations": ["Action item 1", "..."],
    "added": {
      "binding/SkiaSharp/SKFoo.cs": {
        "summary": "New wrapper for sk_foo_bar API — creates SKFoo with factory method",
        "relatedFiles": [
          { "path": "src/c/sk_foo.cpp", "relationship": "C API implementation" }
        ]
      }
    },
    "changed": {
      "binding/SkiaSharp/SKSurface.cs": {
        "summary": "New DrawSurface overload with SKSamplingOptions parameter"
      }
    }
  }
}
```

Categories:
- `added` — new C# files (new wrappers, new test files)
- `changed` — modified C# files (updated wrappers, new overloads, signature changes)

Use `relatedFiles` to cross-link companion PR files to their interop counterparts
(e.g., a C# wrapper → its C API implementation in the interop section).
