# The -aot SDK image includes the native toolchain NativeAOT needs (clang, zlib).
FROM mcr.microsoft.com/dotnet/sdk:11.0-aot AS build
WORKDIR /app

RUN mkdir packages
COPY . .

ARG TARGETARCH
RUN if [ "$TARGETARCH" = "arm64" ]; then RID=linux-arm64; else RID=linux-x64; fi && \
    dotnet publish SkiaSharpSample/ -c Release -r $RID -p:PublishAot=true -o /app/out

# A NativeAOT app is a native executable, so it only needs the runtime dependencies, not .NET.
# Chiseled images are minimal and run as a non-root user.
FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled
WORKDIR /app

COPY --from=build /app/out .

ENTRYPOINT ["./SkiaSharpSample"]
