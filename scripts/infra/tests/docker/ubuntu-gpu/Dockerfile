# Containerized test environment — Ubuntu 24.04 (glibc) with a software GPU stack.
#
# This image is the ENVIRONMENT the full desktop .NET test suite (tests-container --suite=full)
# runs inside on Linux. It replaces running those tests directly on a hosted Ubuntu agent, so the
# Linux build agents can be Azure Linux while the tests still cover Ubuntu, OpenGL (Ganesh),
# Vulkan (Ganesh and Graphite) and GTK4.
#
# It is consumed by the bootstrapper's `docker:` feature (scripts/azure-templates-jobs-bootstrapper.yml),
# which builds it and then runs:
#
#   docker run --volume <repo>:/work skiasharp /bin/sh /work/cmd.sh
#   # where cmd.sh = "dotnet tool restore" + "dotnet cake --target=tests-container --suite=full ..."
#
# The repository (including output/native/linux/<arch>/libSkiaSharp.so from the `native` artifact)
# is mounted at /work at run time, so there is intentionally no COPY of the repo here.
#
# The entrypoint starts Xvfb before running the command, and the GPU environment below forces Mesa
# software rendering so the output is deterministic (see scripts/infra/tests/start-xvfb.sh).

FROM mcr.microsoft.com/mirror/docker/library/ubuntu:24.04

# Reuse the pinned, portable .NET SDK from the official image rather than downloading an installer.
COPY --from=mcr.microsoft.com/dotnet/sdk:11.0.100-azurelinux3.0 /usr/share/dotnet /usr/share/dotnet

# - .NET prerequisites: ca-certificates, libicu, git (used by the build scripts)
# - fonts: fontconfig, DejaVu ("DejaVu Sans" is DefaultFontFamily on Linux) and the ancient
#   scripts fonts ("Symbola", one of the Linux UnicodeFontFamilies)
# - X/GL: Xvfb plus Mesa GLX/DRI for the Ganesh GL tests (GlxContext)
# - Vulkan: the loader plus Mesa lavapipe for the Ganesh and Graphite Vulkan tests
# - GTK4: for SkiaSharp.Views.Gtk4.Tests
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        ca-certificates libicu74 git curl \
        fontconfig fonts-dejavu-core fonts-ancient-scripts \
        xvfb xauth mesa-utils libgl1 libgl1-mesa-dri libglx-mesa0 libegl1 \
        libvulkan1 mesa-vulkan-drivers vulkan-tools \
        libgtk-4-1 \
    && rm -rf /var/lib/apt/lists/* \
    && ln -s /usr/share/dotnet/dotnet /usr/bin/dotnet \
    && fc-cache -f

ENV DOTNET_ROOT=/usr/share/dotnet \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DISPLAY=:99 \
    LIBGL_ALWAYS_SOFTWARE=1 \
    GALLIUM_DRIVER=softpipe \
    VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.x86_64.json \
    VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.x86_64.json

COPY entrypoint.sh /usr/local/bin/entrypoint.sh
RUN chmod +x /usr/local/bin/entrypoint.sh

WORKDIR /work
ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
