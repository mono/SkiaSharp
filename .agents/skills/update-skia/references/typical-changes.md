# Files Changed in a Typical Update

| Repository | File | Change |
|-----------|------|--------|
| dotnet/skia | `BUILD.gn` | Merge conflict resolution (most complex) |
| dotnet/skia | `DEPS` | Merge conflict resolution |
| dotnet/skia | `include/core/SkMilestone.h` | New milestone number (from upstream) |
| dotnet/skia | `include/c/sk_types.h` | Enum/type updates, `SK_C_INCREMENT` reset |
| dotnet/skia | `src/c/*.cpp` | C API fixes for new C++ APIs |
| dotnet/skia | `src/c/sk_enums.cpp` | Enum mapping updates |
| dotnet/skia | `src/c/sk_types_priv.h` | Include path + type conversion updates |
| dotnet/SkiaSharp | `.gitmodules` | Submodule branch name |
| dotnet/SkiaSharp | `externals/skia` | Submodule pointer |
| dotnet/SkiaSharp | `scripts/VERSIONS.txt` | All version numbers |
| dotnet/SkiaSharp | `cgmanifest.json` | Security tracking |
| dotnet/SkiaSharp | `scripts/azure-templates-variables.yml` | CI config (`SKIASHARP_VERSION`) |
| dotnet/SkiaSharp | `native/*/build.cake` | Per-platform GN flag updates (check for removed declare_args) |
| dotnet/SkiaSharp | `binding/SkiaSharp/Generated` | Regenerated |
| dotnet/SkiaSharp | `binding/SkiaSharp/Definitions.cs` | Type definitions, new enums |
| dotnet/SkiaSharp | `binding/SkiaSharp/EnumMappings.cs` | Enum mappings |
| dotnet/SkiaSharp | `binding/SkiaSharp/GRDefinitions.cs` | GPU type changes |
| dotnet/SkiaSharp | `binding/libSkiaSharp.json` | Type config |
| dotnet/SkiaSharp | `tests/Tests/SkiaSharp/*.cs` | Test updates |
