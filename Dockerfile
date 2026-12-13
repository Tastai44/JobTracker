# syntax=docker/dockerfile:1

# ---- build ----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
WORKDIR /src

# Restore first, from the project files only, so the package layer is cached until a project file changes.
COPY global.json ./
COPY src/JobTracker.Domain/JobTracker.Domain.csproj                 src/JobTracker.Domain/
COPY src/JobTracker.Application/JobTracker.Application.csproj       src/JobTracker.Application/
COPY src/JobTracker.Infrastructure/JobTracker.Infrastructure.csproj src/JobTracker.Infrastructure/
COPY src/JobTracker.API/JobTracker.API.csproj                       src/JobTracker.API/
RUN dotnet restore src/JobTracker.API/JobTracker.API.csproj

COPY src/ src/
RUN dotnet publish src/JobTracker.API/JobTracker.API.csproj \
        --configuration Release --no-restore --output /app /p:UseAppHost=false

# ---- runtime --------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine AS runtime
WORKDIR /app

# Alpine images run in invariant globalization mode without ICU. The API needs no culture data, and invariant
# mode still upper-cases all Unicode text (used by name normalization and search).
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app .

# The non-root user that the .NET images provide.
USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=3 \
    CMD wget --quiet --spider http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "JobTracker.API.dll"]
