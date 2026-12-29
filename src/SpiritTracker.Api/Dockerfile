# Build context is the repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/SpiritTracker.Contracts/SpiritTracker.Contracts.csproj src/SpiritTracker.Contracts/
COPY src/SpiritTracker.Api/SpiritTracker.Api.csproj src/SpiritTracker.Api/
RUN dotnet restore src/SpiritTracker.Api/SpiritTracker.Api.csproj
COPY src/SpiritTracker.Contracts/ src/SpiritTracker.Contracts/
COPY src/SpiritTracker.Api/ src/SpiritTracker.Api/
RUN dotnet publish src/SpiritTracker.Api/SpiritTracker.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# 8080: the site and API. 8090: /internal/work for the load demo, reachable only inside the cluster.
ENV ASPNETCORE_URLS="http://+:8080;http://+:8090" \
    DOTNET_gcServer=0
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080 8090
ENTRYPOINT ["dotnet", "SpiritTracker.Api.dll"]
