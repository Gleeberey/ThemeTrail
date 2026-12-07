# ThemeTrail data importer image. Build context: backend/
# docker build -f backend/tools/ThemeTrail.DataImporter/Dockerfile -t themetrail-importer backend
# The catalog is mounted at runtime (see docker-compose.yml).

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY tools/ThemeTrail.DataImporter/ThemeTrail.DataImporter.csproj tools/ThemeTrail.DataImporter/
RUN dotnet restore tools/ThemeTrail.DataImporter/ThemeTrail.DataImporter.csproj
COPY tools/ThemeTrail.DataImporter/ tools/ThemeTrail.DataImporter/
RUN dotnet publish tools/ThemeTrail.DataImporter/ThemeTrail.DataImporter.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ThemeTrail.DataImporter.dll"]
CMD ["import", "--catalog", "/data/enriched/catalog.json"]
