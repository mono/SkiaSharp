#!/usr/bin/env bash

set -euo pipefail

CHROME_VERSION="150.0.7871.186-1"
CHROME_SHA256="4193e00b6d5d5969ee63f7a69596868f546aa0e8cb077b3e0bf9cc1e2c719d00"
CHROME_PACKAGE_URL="https://dl.google.com/linux/chrome/deb/pool/main/g/google-chrome-stable/google-chrome-stable_${CHROME_VERSION}_amd64.deb"
CHROME_RPM_SHA256="918565ec80808f179b9b768f173af200d9c97f0a424700a510084a8a593d2796"
CHROME_RPM_URL="https://dl.google.com/linux/chrome/rpm/stable/x86_64/google-chrome-stable-${CHROME_VERSION}.x86_64.rpm"

install_azure_linux_browser_dependencies() {
    sudo tdnf install -y \
        gtk3 alsa-lib cups-libs nss nspr at-spi2-atk atk \
        libXcomposite libXdamage libXrandr libXext libXfixes libxkbcommon \
        mesa-libgbm vulkan-loader xdg-utils wget dbus curl-libs \
        fontconfig dejavu-sans-fonts
}

install_ubuntu_browser_dependencies() {
    if [[ ! -r /etc/os-release ]]; then
        echo "Cannot identify Ubuntu version for browser dependencies." >&2
        exit 1
    fi

    # shellcheck disable=SC1091
    . /etc/os-release
    if [[ "${ID:-}" != "ubuntu" ]]; then
        echo "Ubuntu browser dependencies are supported only on Ubuntu 24.04 and 26.04." >&2
        exit 1
    fi

    case "${VERSION_ID:-}" in
        24.04|26.04) ;;
        *)
            echo "Ubuntu browser dependencies are supported only on Ubuntu 24.04 and 26.04." >&2
            exit 1
            ;;
    esac

    sudo apt-get update
    sudo apt-get install -y --no-install-recommends \
        fonts-dejavu-core fonts-liberation fonts-noto-color-emoji \
        libasound2t64 libatk-bridge2.0-0t64 libatk1.0-0t64 libatspi2.0-0t64 \
        libcairo2 libcups2t64 libdbus-1-3 libdrm2 libfontconfig1 libfreetype6 \
        libgbm1 libglib2.0-0t64 libnspr4 libnss3 libpango-1.0-0 libwayland-client0 \
        libx11-6 libxcb1 libxcomposite1 libxdamage1 libxext6 libxfixes3 \
        libxkbcommon0 libxrandr2

    if [[ "$VERSION_ID" == "26.04" ]]; then
        echo "##vso[task.setvariable variable=PLAYWRIGHT_HOST_PLATFORM_OVERRIDE]ubuntu24.04-x64"
    fi
}

if [[ "${1:-}" == "--dependencies-only" ]]; then
    if command -v tdnf >/dev/null 2>&1; then
        install_azure_linux_browser_dependencies
    elif command -v apt-get >/dev/null 2>&1; then
        install_ubuntu_browser_dependencies
    else
        echo "--dependencies-only requires tdnf or apt-get." >&2
        exit 1
    fi

    echo "##vso[task.setvariable variable=PLAYWRIGHT_INSTALL_WITH_DEPS]false"
    exit 0
elif [[ "$#" -gt 0 ]]; then
    echo "Usage: $0 [--dependencies-only]" >&2
    exit 2
fi

download_package() {
    local url="$1" sha256="$2" output="$3"
    curl --fail --location --retry 5 --output "$output" "$url"
    local actual_sha256
    actual_sha256="$(sha256sum "$output" | cut -d' ' -f1)"
    if [[ "$actual_sha256" != "$sha256" ]]; then
        echo "Chrome SHA-256 mismatch: expected $sha256, got $actual_sha256" >&2
        exit 1
    fi
}

if command -v google-chrome >/dev/null 2>&1; then
    chrome_path="$(command -v google-chrome)"
elif command -v tdnf >/dev/null 2>&1; then
    # Azure Linux: install Chrome's runtime libraries from the distro, then the pinned rpm.
    # The rpm also requires liberation-fonts, which Azure Linux does not ship, so its
    # dependency check is skipped (DejaVu provides the fallback fonts). Its scriptlets only
    # register a yum repository and alternatives, so they are skipped too.
    package="$(mktemp --suffix=.rpm)"
    trap 'rm -f "$package"' EXIT

    download_package "$CHROME_RPM_URL" "$CHROME_RPM_SHA256" "$package"

    package_nvra="$(rpm -qp --queryformat '%{NAME} %{VERSION}-%{RELEASE} %{ARCH}' "$package")"
    if [[ "$package_nvra" != "google-chrome-stable $CHROME_VERSION x86_64" ]]; then
        echo "Unexpected Chrome package: $package_nvra" >&2
        exit 1
    fi

    install_azure_linux_browser_dependencies
    sudo rpm -i --nodeps --noscripts "$package"

    chrome_path="/opt/google/chrome/google-chrome"
else
    package="$(mktemp --suffix=.deb)"
    trap 'rm -f "$package"' EXIT

    download_package "$CHROME_PACKAGE_URL" "$CHROME_SHA256" "$package"

    package_name="$(dpkg-deb --field "$package" Package)"
    package_version="$(dpkg-deb --field "$package" Version)"
    package_architecture="$(dpkg-deb --field "$package" Architecture)"
    if [[ "$package_name" != "google-chrome-stable" ||
          "$package_version" != "$CHROME_VERSION" ||
          "$package_architecture" != "amd64" ]]; then
        echo "Unexpected Chrome package: $package_name $package_version $package_architecture" >&2
        exit 1
    fi

    sudo apt-get update
    sudo apt-get install -y "$package"

    chrome_path="$(command -v google-chrome)"
fi

"$chrome_path" --version
echo "##vso[task.setvariable variable=CHROME_PATH]$chrome_path"
