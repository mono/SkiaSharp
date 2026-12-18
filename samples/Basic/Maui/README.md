# SkiaSharp MAUI Sample

Demonstrates SkiaSharp views in a .NET MAUI app with Shell navigation, cross-platform dark/light theming, and touch interaction.

## Sample Pages

This sample shows how to integrate SkiaSharp views into a .NET MAUI app using XAML pages. The `SKCanvasView` and `SKGLView` are placed declaratively in `.xaml` files alongside standard MAUI controls, with Shell flyout navigation for page switching.

### CPU

A static scene rendered on the CPU — a radial gradient background overlaid with semi-transparent colored circles and centered "SkiaSharp" text.

**Features:**

- **`SKCanvasView`** — Software-rendered canvas that maps to the platform-native SkiaSharp view on each target (Android, iOS, Mac Catalyst, Windows).
- **`SKShader`** — Radial gradient background created with `SKShader.CreateRadialGradient`.
- **`SKCanvas.DrawCircle`** — Semi-transparent colored circles composited over the gradient.
- **`SKCanvas.DrawText`** — Centered "SkiaSharp" text rendered with measured alignment.
- **`SKTypeface`** — Custom font loaded from an embedded resource via `SKTypeface.FromStream`.

### GPU

A real-time animated shader running at full frame rate on the GPU, with touch interaction that adds a white-hot blob to the metaball field.

**Features:**

- **`SKGLView`** — Hardware-accelerated canvas that maps per-platform: `SKGLTextureView` on Android, `SKGLView` on iOS, `SKMetalView` on Mac Catalyst, `SKSwapChainPanel` on Windows.
- **`SKRuntimeEffect`** — SkSL metaball "lava lamp" shader compiled at runtime with `SKRuntimeEffect.BuildShader`.
- **`EnableRenderLoop`** — Continuous animation driven by the platform's render loop.
- **Touch interaction** — Touch position is passed as a shader uniform via MAUI's `Touch` event.

### Drawing

A freehand drawing canvas with a color palette, brush size slider, and clear button.

**Features:**

- **`SKCanvasView`** — Software-rendered canvas invalidated on demand after each stroke or clear.
- **`SKPath`** — Freehand strokes captured as paths with `MoveTo` and `LineTo` from touch events.
- **`SKTouchEventArgs`** — Cross-platform touch tracking for press, move, and release.
- **Color palette** — Six selectable colors with dark/light mode variants.
- **Brush size** — Adjustable stroke width via a MAUI `Slider` control.

### Lottie

`SKLottieView` is part of `SkiaSharp.Views.Maui.Controls` and uses the existing
`UseSkiaSharp()` setup. The page loads the shared Gallery logo as a MAUI packaged
asset and demonstrates play, pause, stop, restart, speed and finite/infinite
repetition. Loading errors and completion are displayed separately from playback
progress.

```xml
<skia:SKLottieView Source="animation.json"
                  RepeatCount="-1"
                  AnimationFailed="OnAnimationFailed" />
```

The control supports UTF-8 JSON, embedded assets, installed fonts, and dotLottie
v1/v2 packages. For external images or fonts in standalone JSON, provide a
resolver that opens a fresh stream for each requested relative path:

```csharp
var source = SKLottieImageSource.FromFile("animations/intro.json");
source.OpenAsset = (path, token) =>
{
    token.ThrowIfCancellationRequested();
    return FileSystem.OpenAppPackageFileAsync($"animations/{path}");
};
lottieView.Source = source;
```

Resources inside a dotLottie package are resolved from that package instead.
Set `AnimationId` to select an entry; leave it unset to use the package's initial
animation or first declared animation.

```csharp
lottieView.Source = new SKFileLottieImageSource
{
    File = "illustrations.lottie",
    AnimationId = "success"
};
```

Changing the ID loads that animation; it does not play a playlist or run state
machines, themes, or audio. The loader does not fetch animation-referenced URLs
on its own. A resolver can handle relative paths or explicitly allowed HTTP(S)
URLs; give it access only to the app's intended files or endpoints.

Use a fresh-stream factory for custom acquisition, including HTTP authentication:

```csharp
lottieView.Source = SKLottieImageSource.FromStream(
    token => appHttpClient.GetStreamAsync(animationUri, token));
```

The loader disposes each returned stream, not the application-owned client.
Relative file sources use the MAUI app package; absolute paths use the filesystem.
Playback time is relative to the composition in point, and a playback range's end
is exclusive. Applications can change `Source` from `AnimationCompleted`; there is
no built-in next-animation queue. Natural completion occurs only after finite
repeats, not after each iteration of an infinite animation.

The default template is software-rendered. A custom `ControlTemplate` may supply
an `SKGLView` named `PART_DrawingSurface` instead. The control owns frame scheduling
for that surface; do not add another timer or enable its render loop yourself.
Dispose a view when it will no longer be reused; temporary navigation/detachment
suspends and releases its animation so a fresh source can load on reattachment.

When migrating from `SkiaSharp.Extended.UI.Maui`, replace the XAML namespace with
`clr-namespace:SkiaSharp.Views.Maui.Controls;assembly=SkiaSharp.Views.Maui.Controls`.
Keep the existing `UseSkiaSharp()` registration. The old Extended and new control
types are not binary interchangeable.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- MAUI workload: `dotnet workload install maui`

## Running the Sample

Build and run for a specific platform:

```bash
dotnet build -f net10.0-maccatalyst
dotnet build -f net10.0-android
dotnet build -f net10.0-ios
```

To start on a different page, change `DefaultPage` in `App.xaml.cs`:

```csharp
public static SamplePage DefaultPage { get; set; } = SamplePage.Gpu;
```

Available pages: `Cpu` (default), `Gpu`, `Drawing`, `Lottie`

## Screenshots

### Light Mode

| CPU | GPU | Drawing |
|---|---|---|
| <img src="screenshots/cpu-light.png" width="300" alt="CPU"> | <img src="screenshots/gpu-light.png" width="300" alt="GPU"> | <img src="screenshots/drawing-light.png" width="300" alt="Drawing"> |

### Dark Mode

| CPU | GPU | Drawing |
|---|---|---|
| <img src="screenshots/cpu-dark.png" width="300" alt="CPU Dark"> | <img src="screenshots/gpu-dark.png" width="300" alt="GPU Dark"> | <img src="screenshots/drawing-dark.png" width="300" alt="Drawing Dark"> |
