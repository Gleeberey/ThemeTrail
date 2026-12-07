# ThemeTrail API image. Build context: backend/
# docker build -f backend/Dockerfile -t themetrail-api backend

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY ThemeTrail.Api/ThemeTrail.Api.csproj ThemeTrail.Api/
COPY shared/ThemeTrail.Contracts/ThemeTrail.Contracts.csproj shared/ThemeTrail.Contracts/
RUN dotnet restore ThemeTrail.Api/ThemeTrail.Api.csproj
COPY ThemeTrail.Api/ ThemeTrail.Api/
COPY shared/ThemeTrail.Contracts/ shared/ThemeTrail.Contracts/
RUN dotnet publish ThemeTrail.Api/ThemeTrail.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
COPY --from=build /app .
# Non-root user shipped with the official .NET images.
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=10s --retries=3 \
    CMD wget -qO- http://127.0.0.1:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "ThemeTrail.Api.dll"]
