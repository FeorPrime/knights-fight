FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS managed-build
WORKDIR /src
COPY kf.bot/kf.bot.csproj kf.bot/
COPY kf.sdk/wrappers/dotnet/Kf.Sdk/Kf.Sdk.csproj kf.sdk/wrappers/dotnet/Kf.Sdk/
RUN dotnet restore kf.bot/kf.bot.csproj
COPY kf.bot/ kf.bot/
COPY kf.sdk/wrappers/dotnet/Kf.Sdk/ kf.sdk/wrappers/dotnet/Kf.Sdk/
RUN dotnet publish kf.bot/kf.bot.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble AS native-build
RUN sed -i 's|http://|https://|g' /etc/apt/sources.list.d/ubuntu.sources \
    && apt-get update \
    && apt-get install -y --no-install-recommends cmake g++-14 git libcurl4-openssl-dev libssl-dev ninja-build \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /src/kf.sdk
COPY kf.sdk/CMakeLists.txt ./
COPY kf.sdk/cmake/ cmake/
COPY kf.sdk/include/ include/
COPY kf.sdk/src/ src/
RUN cmake -S . -B /build -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_CXX_COMPILER=g++-14 \
        -DKF_SDK_BUILD_TESTS=OFF -DKF_SDK_INSTALL=OFF \
    && cmake --build /build --target kf_sdk_c --parallel 2

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble
RUN sed -i 's|http://|https://|g' /etc/apt/sources.list.d/ubuntu.sources \
    && apt-get update \
    && apt-get install -y --no-install-recommends libcurl4t64 libssl3t64 libstdc++6 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=managed-build /out/ ./
COPY --from=native-build /build/libkf_sdk_c.so ./
ENV KF_SDK_LIBRARY=/app/libkf_sdk_c.so
ENTRYPOINT ["/bin/sh", "-c", "exec dotnet /app/kf.bot.dll \"$@\" >/dev/null 2>&1", "kf.bot"]
