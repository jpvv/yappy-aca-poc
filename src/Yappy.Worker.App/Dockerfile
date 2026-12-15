# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution and projects
COPY Yappy.Aca.Poc.sln ./
COPY src/Yappy.Contracts/ ./src/Yappy.Contracts/
COPY src/Yappy.Processing/ ./src/Yappy.Processing/
COPY src/Yappy.Worker.App/ ./src/Yappy.Worker.App/
COPY src/Yappy.Worker.Job/ ./src/Yappy.Worker.Job/
COPY src/Yappy.Producer/ ./src/Yappy.Producer/
COPY src/Yappy.Dashboard/ ./src/Yappy.Dashboard/
COPY tests/ ./tests/

# Build
RUN dotnet restore Yappy.Aca.Poc.sln
RUN dotnet build Yappy.Aca.Poc.sln -c Release --no-restore

# Publish Worker.App specifically
RUN dotnet publish src/Yappy.Worker.App/Yappy.Worker.App.csproj -c Release -o /app --no-build

# Publish
RUN dotnet publish src/Yappy.Worker.App/Yappy.Worker.App.csproj -c Release -o /app --no-build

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
