# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy everything
COPY . .

# Restore dependencies (focus on Worker.App and its dependencies)
RUN dotnet restore src/Yappy.Worker.App/Yappy.Worker.App.csproj

# Publish Worker.App directly
RUN dotnet publish src/Yappy.Worker.App/Yappy.Worker.App.csproj -c Release -o /app

# Runtime stage
FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app

# Install curl for health checks
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /app .

# Health check
HEALTHCHECK --interval=30s --timeout=10s --start-period=40s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Yappy.Worker.App.dll"]
