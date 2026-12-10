FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
RUN sed -i 's|http://|https://|g' /etc/apt/sources.list.d/ubuntu.sources \
    && apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 5050
EXPOSE 8081
EXPOSE 5050/udp

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["kf.api/kf.api.csproj", "kf.api/"]
COPY ["kf.game/kf.game.csproj", "kf.game/"]
ARG NUGET_PROXY
RUN if [ -n "$NUGET_PROXY" ]; then \
        export http_proxy="$NUGET_PROXY" https_proxy="$NUGET_PROXY" no_proxy= NO_PROXY=; \
    fi; \
    dotnet restore "kf.api/kf.api.csproj"
COPY . .
WORKDIR "/src/kf.api"
RUN dotnet build "./kf.api.csproj" -c $BUILD_CONFIGURATION --no-restore -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./kf.api.csproj" -c $BUILD_CONFIGURATION --no-restore -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "kf.api.dll"]
