# syntax=docker/dockerfile:1
ARG UBUNTU_MIRROR=https://mirror.yandex.ru/ubuntu
ARG UBUNTU_PORTS_MIRROR=https://mirror.yandex.ru/ubuntu-ports
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS managed-build
WORKDIR /src
COPY kf.game/kf.game.csproj kf.game/
COPY kf.bot/kf.bot.csproj kf.bot/
COPY kf.sdk/wrappers/dotnet/Kf.Sdk/Kf.Sdk.csproj kf.sdk/wrappers/dotnet/Kf.Sdk/
ARG NUGET_PROXY
RUN if [ -n "$NUGET_PROXY" ]; then \
        export http_proxy="$NUGET_PROXY" https_proxy="$NUGET_PROXY" no_proxy= NO_PROXY=; \
    fi; \
    dotnet restore kf.bot/kf.bot.csproj
COPY kf.sdk/wrappers/dotnet/Kf.Sdk/ kf.sdk/wrappers/dotnet/Kf.Sdk/
COPY kf.game/ kf.game/
COPY kf.bot/ kf.bot/
RUN dotnet publish kf.bot/kf.bot.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble AS native-build
ARG UBUNTU_MIRROR
ARG UBUNTU_PORTS_MIRROR
RUN case "$(dpkg --print-architecture)" in \
        amd64|i386) mirror="$UBUNTU_MIRROR" ;; \
        *) mirror="$UBUNTU_PORTS_MIRROR" ;; \
    esac \
    && sed -i "s|^URIs:.*|URIs: ${mirror}|" /etc/apt/sources.list.d/ubuntu.sources \
    && apt-get -o Acquire::Retries=3 -o APT::Update::Error-Mode=any update \
    && apt-get install -y --no-install-recommends ccache cmake g++-14 git libcurl4-openssl-dev libssl-dev ninja-build \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /src/kf.sdk
COPY kf.sdk/CMakeLists.txt ./
COPY kf.sdk/cmake/ cmake/
COPY kf.sdk/include/ include/
COPY kf.sdk/src/ src/
RUN --mount=type=cache,id=kf-bot-ccache,target=/var/cache/ccache \
    CCACHE_DIR=/var/cache/ccache cmake -S . -B /build -G Ninja \
        -DCMAKE_BUILD_TYPE=Release -DCMAKE_CXX_COMPILER=g++-14 -DCMAKE_CXX_COMPILER_LAUNCHER=ccache \
        -DKF_SDK_BUILD_TESTS=OFF -DKF_SDK_INSTALL=OFF \
    && CCACHE_DIR=/var/cache/ccache cmake --build /build --target kf_sdk_c --parallel 2

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble
ARG UBUNTU_MIRROR
ARG UBUNTU_PORTS_MIRROR
RUN case "$(dpkg --print-architecture)" in \
        amd64|i386) mirror="$UBUNTU_MIRROR" ;; \
        *) mirror="$UBUNTU_PORTS_MIRROR" ;; \
    esac \
    && sed -i "s|^URIs:.*|URIs: ${mirror}|" /etc/apt/sources.list.d/ubuntu.sources \
    && apt-get -o Acquire::Retries=3 -o APT::Update::Error-Mode=any update \
    && apt-get install -y --no-install-recommends libcurl4t64 libssl3t64 libstdc++6 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --link --from=native-build /build/libkf_sdk_c.so ./
COPY --from=managed-build /out/ ./
ENV KF_SDK_LIBRARY=/app/libkf_sdk_c.so
ENTRYPOINT ["/bin/sh", "-c", "exec dotnet /app/kf.bot.dll \"$@\" >/dev/null 2>&1", "kf.bot"]
