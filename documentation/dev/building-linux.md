# Building on Linux

This guide covers building libSkiaSharp.so for Linux distributions.

## Prerequisites

- **.NET SDK pinned by the repository** - See `global.json` for the required version
- **Python 3**
- **Clang 14+**
- **Make**
- **Ninja** (build system)

## Downloading

The first step is to clone the [**dotnet/SkiaSharp**](https://github.com/dotnet/SkiaSharp) repository:

```bash
git clone https://github.com/dotnet/SkiaSharp.git
cd SkiaSharp
```

Google's [**depot_tools**](https://chromium.googlesource.com/chromium/tools/depot_tools.git) will be downloaded automatically during the build process.

## Building

The easiest way to build is using the Cake build script:

```bash
# Download dependencies and build native library
dotnet cake --target=externals-linux

# Or build everything including managed code
dotnet cake --target=Everything
```

### Manual Building

If you need more control, you can build manually:

1. Clone the skia submodule and sync dependencies:
   ```bash
   git submodule update --init --recursive
   cd externals/skia
   python3 tools/git-sync-deps
   ```

2. Generate build files:
   ```bash
   ./bin/gn gen 'out/linux/x64' --args='
       is_official_build=true skia_enable_tools=false
       target_os="linux" target_cpu="x64"
       skia_use_icu=false skia_use_sfntly=false
       skia_use_dng_sdk=false skia_use_piex=false
       skia_use_system_expat=false skia_use_system_freetype2=false 
       skia_use_system_libjpeg_turbo=false skia_use_system_libpng=false 
       skia_use_system_libwebp=false skia_use_system_zlib=false
       skia_enable_gpu=true
       extra_cflags=[ "-DSKIA_C_DLL" ]'
   ```

   > The latest arguments can be found in [`native/linux/build.cake`](https://github.com/dotnet/SkiaSharp/blob/main/native/linux/build.cake)

3. Build:
   ```bash
   ninja -C 'out/linux/x64' SkiaSharp
   ```

## Customizing

To customize the build, modify the `--args` value:

| Option | Example |
|--------|---------|
| Disable GPU | `skia_enable_gpu=false` |
| Static library | `is_static_skiasharp=true` |
| Custom compilers | `cc="gcc" cxx="g++" ar="ar"` |
| Extra C/C++ flags | `extra_cflags=[ "-O3" ]` |
| Extra linker flags | `extra_ldflags=[ "-fuse-ld=lld" ]` |

## Docker

Building for different Linux distributions is easier with Docker. The repository includes Dockerfiles for various configurations.

```bash
# Build the Docker image
cd scripts/infra/native/linux/docker/alpine
docker build --tag skiasharp-alpine --build-arg BUILD_ARCH=x64 .

# Run the build
docker run --rm --name skiasharp-alpine --volume $(pwd):/work skiasharp-alpine \
    /bin/bash -c "dotnet tool restore && dotnet cake --target=externals-linux-clang-cross --buildarch=x64 --variant=alpine"

# Fix file ownership if needed
chown -R $(id -u):$(id -g) .
```

> See the `scripts/infra/native/linux/docker/` directory for available Dockerfiles.

Keep build-only downloads and temporary files out of image layers: disable package
download caches where supported, or remove them in the same `RUN` that creates them.
Use `.dockerignore` to scope the build context to required inputs, and mount the
checkout at runtime for CI toolchain images. Keep installed SDK files and runtime
caches such as fontconfig's font indexes.

### Alpine bootstrap

The Alpine cross-compilation image downloads the x86_64 host `apk-tools-static`
package from Alpine's official package CDN. The Dockerfile pins its exact package
version and SHA-256; verification must pass before extracting or executing
`sbin/apk.static`. The same host tool installs packages for every target sysroot,
including the no-dependencies builds.

When updating the bootstrap package, update its version and archive checksum
together and rebuild the image. Keep package signature verification enabled for
sysroot installs. Download timeouts, missing pinned packages, and checksum
mismatches are build failures; do not bypass verification or substitute an
unpinned tool. If the pinned package is unavailable, restore that exact artifact
or review and validate an explicit pin update.