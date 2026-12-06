# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props OutdoorGoNoGo.slnx ./
COPY src/OutdoorGoNoGo.App/OutdoorGoNoGo.App.csproj src/OutdoorGoNoGo.App/
RUN dotnet restore src/OutdoorGoNoGo.App/OutdoorGoNoGo.App.csproj

COPY src/OutdoorGoNoGo.App/ src/OutdoorGoNoGo.App/
RUN dotnet publish src/OutdoorGoNoGo.App/OutdoorGoNoGo.App.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

# ADR-004: 256MB~512MB 소형 컨테이너 OOMKilled(Exit 137) 방지용 DATAS + GC 힙 상한(~62%)
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_GCDynamicAdaptationMode=1 \
    DOTNET_GCHeapHardLimitPercent=3E \
    Storage__SqlitePath=/data/outdoor.db

RUN mkdir -p /data && chown -R $APP_UID:$APP_UID /data
COPY --from=build /app/publish ./

USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "OutdoorGoNoGo.App.dll"]
