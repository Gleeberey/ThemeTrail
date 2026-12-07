# ThemeTrail catalog enrichment service image. Build context: backend/
# docker build -f backend/services/ThemeTrail.EnrichmentService/Dockerfile -t themetrail-enrichment backend
#
# The curated route definitions (data/curation/routes.json) live outside the build context; mount the file
# read-only at /app/data/routes.json (the default of Enrichment__RoutesFile below).

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY shared/ThemeTrail.Contracts/ThemeTrail.Contracts.csproj shared/ThemeTrail.Contracts/
COPY tools/ThemeTrail.DataImporter/ThemeTrail.DataImporter.csproj tools/ThemeTrail.DataImporter/
COPY services/ThemeTrail.EnrichmentService/ThemeTrail.EnrichmentService.csproj services/ThemeTrail.EnrichmentService/
RUN dotnet restore services/ThemeTrail.EnrichmentService/ThemeTrail.EnrichmentService.csproj
COPY shared/ shared/
COPY tools/ThemeTrail.DataImporter/ tools/ThemeTrail.DataImporter/
COPY services/ThemeTrail.EnrichmentService/ services/ThemeTrail.EnrichmentService/
RUN dotnet publish services/ThemeTrail.EnrichmentService/ThemeTrail.EnrichmentService.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Enrichment__RoutesFile=/app/data/routes.json
COPY --from=build /app .
# Non-root user shipped with the official .NET images.
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=10s --retries=3 \
    CMD wget -qO- http://127.0.0.1:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "ThemeTrail.EnrichmentService.dll"]
