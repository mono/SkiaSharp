# SkiaSharp Docker Console Sample

Demonstrates SkiaSharp rendering inside a Docker container. Renders a radial gradient background with semi-transparent circles and centered text, then saves it as a PNG — the same visual as the other SkiaSharp samples.

Includes Dockerfiles for both Linux and Windows (Nano Server) containers, and a Linux Dockerfile that compiles the app with NativeAOT.

**Features:**

- **`SKSurface`** — Creates a CPU-rendered surface and saves it as a PNG.
- **`SKShader`** — Radial gradient background created with `SKShader.CreateRadialGradient`.
- **`SKCanvas.DrawCircle`** — Semi-transparent colored circles composited over the gradient.
- **`SKCanvas.DrawText`** — Centered text rendered with measured alignment. Text is customizable via command-line argument.
- **Bundled Noto Sans** — Copies the font to the output directory and loads it with `SKTypeface.FromFile`, so text renders without installed system fonts.

- **Linux container** — Uses `SkiaSharp.NativeAssets.Linux.NoDependencies` (no system packages required).
- **Windows container** — Uses `SkiaSharp.NativeAssets.NanoServer` on Nano Server LTSC 2025.

## Font license

Noto Sans is Copyright 2022 The Noto Project Authors and licensed under the
[SIL Open Font License 1.1](https://github.com/notofonts/latin-greek-cyrillic/blob/main/OFL.txt).
It may be used, embedded, and redistributed with applications under that license.

## Requirements

- [Docker](https://docs.docker.com/get-docker/)

## Running the Sample

Run these commands from this sample's folder.

### Linux

```bash
docker build --tag skiasharpsample/console --file linux.Dockerfile .
docker run --rm skiasharpsample/console
```

With custom text:

```bash
docker run --rm skiasharpsample/console "Hello World!"
```

### Linux (NativeAOT)

Compiles the app to a native executable with the `sdk:11.0-aot` image and runs it on the chiseled `runtime-deps` image, which has no .NET runtime:

```bash
docker build --tag skiasharpsample/console-aot --file linux-aot.Dockerfile .
docker run --rm skiasharpsample/console-aot
```

There is no Windows NativeAOT Dockerfile yet: the .NET SDK images for Windows do not include the C++ build tools NativeAOT needs (see [dotnet/dotnet-docker#6874](https://github.com/dotnet/dotnet-docker/issues/6874)).

### Windows (Nano Server)

```powershell
docker build --tag skiasharpsample/console --file windows.Dockerfile .
docker run --rm skiasharpsample/console
```

### Using the script

```powershell
# Auto-detects platform
./run.ps1

# Or specify explicitly
./run.ps1 -Platform linux
./run.ps1 -Platform windows

# NativeAOT (Linux only)
./run.ps1 -Aot
```
