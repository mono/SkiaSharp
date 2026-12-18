# SkiaSharp Architecture

This document explains SkiaSharp's three-layer design and how data flows between C++, C, and C#.

## Three-Layer Architecture

```
C# Wrapper Layer (binding/SkiaSharp/)
    ↓ P/Invoke
C API Layer (externals/skia/src/c/)
    ↓ Type casting
C++ Skia Library (externals/skia/)
```

**Why this design?**
- C++ exceptions cannot cross P/Invoke boundaries
- C APIs are ABI-stable
- C# provides safety, validation, and idiomatic .NET patterns

## Key Design Principles

1. **Handle-based:** Native objects are `IntPtr` handles in C#
2. **Object identity:** Global `HandleDictionary` ensures one C# wrapper per native handle
3. **Memory safety:** `IDisposable` for cleanup, finalizers as backup
4. **Exception boundaries:** C API never throws; C# validates and throws

## Call Flow Example

```csharp
// C# - validates then calls P/Invoke
public void DrawRect(SKRect rect, SKPaint paint) {
    if (paint == null)
        throw new ArgumentNullException(nameof(paint));
    SkiaApi.sk_canvas_draw_rect(Handle, &rect, paint.Handle);
}
```

```cpp
// C API - minimal wrapper, trusts C# validation
void sk_canvas_draw_rect(sk_canvas_t* canvas, const sk_rect_t* rect, const sk_paint_t* paint) {
    AsCanvas(canvas)->drawRect(*AsRect(rect), *AsPaint(paint));
}
```

## Type Mappings

| C++ | C API | C# P/Invoke | C# Wrapper |
|-----|-------|-------------|------------|
| `SkCanvas*` | `sk_canvas_t*` | `IntPtr` | `SKCanvas` |
| `SkPaint*` | `sk_paint_t*` | `IntPtr` | `SKPaint` |
| `sk_sp<SkImage>` | `sk_image_t*` | `IntPtr` | `SKImage` |
| `SkRect` | `sk_rect_t` | `SKRect` | `SKRect` |
| `SkColor` | `sk_color_t` | `uint` | `SKColor` |

**Naming pattern:** `SkType` → `sk_type_t` → `SKType`

## Function Naming

| C++ | C API | C# |
|-----|-------|-----|
| `SkCanvas::drawRect()` | `sk_canvas_draw_rect()` | `SKCanvas.DrawRect()` |
| `SkPaint::getColor()` | `sk_paint_get_color()` | `SKPaint.Color` (get) |
| `SkPaint::setColor()` | `sk_paint_set_color()` | `SKPaint.Color` (set) |

## Type Conversion Macros (C API)

```cpp
// In sk_types_priv.h - converts between C and C++ types
AsCanvas(sk_canvas_t*) → SkCanvas*
ToCanvas(SkCanvas*)    → sk_canvas_t*
AsPaint(sk_paint_t*)   → SkPaint*
AsRect(sk_rect_t*)     → SkRect*
```

## File Organization

| Layer | Files |
|-------|-------|
| C++ API | `externals/skia/include/core/SkCanvas.h` |
| C API header | `externals/skia/include/c/sk_canvas.h` |
| C API impl | `externals/skia/src/c/sk_canvas.cpp` |
| P/Invoke | `binding/SkiaSharp/Generated/` |
| C# wrapper | `binding/SkiaSharp/SKCanvas.cs` |

## Threading Model

| Object Type | Thread-Safe? | Notes |
|-------------|--------------|-------|
| SKCanvas, SKPaint, SKPath | ❌ No | Keep thread-local |
| SKImage, SKShader, SKTypeface | ✅ Yes | Immutable, can share |
| Object creation | ✅ Yes | Creating different objects on different threads is safe |

**Rule:** Don't use the same mutable object (Canvas/Paint/Path) from multiple threads.

## Skottie Playback

`SkiaSharp.Skottie.Animation` parses, evaluates and renders one native animation.
The internal `AnimationPlayer` in `binding/SkiaSharp.Skottie/Playback/` adds
play/pause/stop, ranges, signed speed and finite/infinite restart or ping-pong
repetition. Its pure timeline accepts caller-supplied elapsed time; it has no
timer, HTTP, UI framework, animation queue or owned drawing surface.

Each player borrows one fixed `Animation`. Dispose the player before the
animation, and serialize evaluation, rendering and disposal. Completion state is
committed before callbacks, which may restart, seek or dispose the player.
Different independently playing consumers need different native animations.
The types remain internal while their contract is evaluated; existing public
`Animation` seek/render APIs remain the offscreen entry point for applications.

Positions and frame offsets are relative to the composition start, even when its
native in point is nonzero. Range ends are exclusive: a logical end position
renders just below that endpoint, accounting for native floating-point precision.
Restart counts mean additional traversals; ping-pong counts mean additional
outward-and-return pairs. The test suite covers both deterministic timeline state
and actual offscreen pixels at composition and range boundaries.

`SkiaSharp.Views.Maui.Controls.SKLottieView` composes that internal player with an
existing `SKCanvasView` or `SKGLView`; it introduces no new public animated base
or platform handler. Controls references Skottie and compiles the canonical
internal playback sources until public promotion. Bindable properties and events
stay on the MAUI dispatcher, while native evaluation/rendering/disposal share a
per-view serialization gate. A software timer only requests paints; GPU templates
use their existing render loop. Detaching stops the driver and removes window
and ancestor subscriptions before releasing the animation.

The MAUI source layer accepts JSON or a dotLottie v1/v2 archive through packaged
files, absolute files, URI acquisition or fresh-stream factories. An archive
supplies its own assets and selects one manifest animation per load; standalone
JSON delegates external assets to an application-provided stream factory. The
loader bounds input and decodes assets through Skottie's resource provider without
extracting archives or following resource URLs on its own. Loading is independent
of playback, and failed or stale loads never install a partially loaded animation.
The Basic MAUI sample demonstrates playback, completion and failure handling.

## Code Generation

- **C API layer:** Hand-written (`externals/skia/src/c/*.cpp`)
- **P/Invoke:** Auto-generated from C headers (`Generated/`)
- **C# wrappers:** Hand-written (`binding/SkiaSharp/SK*.cs`)

```pwsh
pwsh ./utils/generate.ps1                              # Regenerate all
pwsh ./utils/generate.ps1 -Config libSkiaSharp.json    # Regenerate specific config
```
