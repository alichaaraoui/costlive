# Build from the repo root: docker build -f src/CostLive.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore with only project files first, for layer caching.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/CostLive.Contracts/CostLive.Contracts.csproj src/CostLive.Contracts/
COPY src/CostLive.Engine/CostLive.Engine.csproj src/CostLive.Engine/
COPY src/CostLive.Api/CostLive.Api.csproj src/CostLive.Api/
RUN dotnet restore src/CostLive.Api/CostLive.Api.csproj

COPY src/CostLive.Contracts/ src/CostLive.Contracts/
COPY src/CostLive.Engine/ src/CostLive.Engine/
COPY src/CostLive.Api/ src/CostLive.Api/
RUN dotnet publish src/CostLive.Api/CostLive.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CostLive.Api.dll"]
