# 与根 global.json 的 latestPatch 解析结果（10.0.405）对齐，避免基础镜像补丁漂移。
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props BannedSymbols.txt ./
COPY src/WeWant.Iot.Kernel/WeWant.Iot.Kernel.csproj src/WeWant.Iot.Kernel/packages.lock.json src/WeWant.Iot.Kernel/
COPY src/WeWant.Iot.Framework/WeWant.Iot.Framework.csproj src/WeWant.Iot.Framework/packages.lock.json src/WeWant.Iot.Framework/
COPY src/Modules/PlatformGovernance/WeWant.Iot.PlatformGovernance/WeWant.Iot.PlatformGovernance.csproj src/Modules/PlatformGovernance/WeWant.Iot.PlatformGovernance/packages.lock.json src/Modules/PlatformGovernance/WeWant.Iot.PlatformGovernance/
COPY src/Modules/PlatformSupport/WeWant.Iot.PlatformSupport/WeWant.Iot.PlatformSupport.csproj src/Modules/PlatformSupport/WeWant.Iot.PlatformSupport/packages.lock.json src/Modules/PlatformSupport/WeWant.Iot.PlatformSupport/
COPY src/Modules/DeviceAssets/WeWant.Iot.DeviceAssets/WeWant.Iot.DeviceAssets.csproj src/Modules/DeviceAssets/WeWant.Iot.DeviceAssets/packages.lock.json src/Modules/DeviceAssets/WeWant.Iot.DeviceAssets/
COPY src/Modules/RealtimeMonitoring/WeWant.Iot.RealtimeMonitoring/WeWant.Iot.RealtimeMonitoring.csproj src/Modules/RealtimeMonitoring/WeWant.Iot.RealtimeMonitoring/packages.lock.json src/Modules/RealtimeMonitoring/WeWant.Iot.RealtimeMonitoring/
COPY src/Modules/ProductionCoordination/WeWant.Iot.ProductionCoordination/WeWant.Iot.ProductionCoordination.csproj src/Modules/ProductionCoordination/WeWant.Iot.ProductionCoordination/packages.lock.json src/Modules/ProductionCoordination/WeWant.Iot.ProductionCoordination/
COPY src/Modules/PerformanceAnalytics/WeWant.Iot.PerformanceAnalytics/WeWant.Iot.PerformanceAnalytics.csproj src/Modules/PerformanceAnalytics/WeWant.Iot.PerformanceAnalytics/packages.lock.json src/Modules/PerformanceAnalytics/WeWant.Iot.PerformanceAnalytics/
COPY src/Modules/IntegrationEdge/WeWant.Iot.IntegrationEdge/WeWant.Iot.IntegrationEdge.csproj src/Modules/IntegrationEdge/WeWant.Iot.IntegrationEdge/packages.lock.json src/Modules/IntegrationEdge/WeWant.Iot.IntegrationEdge/
COPY src/WeWant.Iot.Host/WeWant.Iot.Host.csproj src/WeWant.Iot.Host/packages.lock.json src/WeWant.Iot.Host/

RUN dotnet restore src/WeWant.Iot.Host/WeWant.Iot.Host.csproj --locked-mode

COPY src/ src/
RUN dotnet publish src/WeWant.Iot.Host/WeWant.Iot.Host.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends tzdata curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "WeWant.Iot.Host.dll"]
