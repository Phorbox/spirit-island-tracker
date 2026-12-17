# Build context is the repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/SpiritTracker.Contracts/SpiritTracker.Contracts.csproj src/SpiritTracker.Contracts/
COPY src/SpiritTracker.Stats/SpiritTracker.Stats.csproj src/SpiritTracker.Stats/
RUN dotnet restore src/SpiritTracker.Stats/SpiritTracker.Stats.csproj
COPY src/SpiritTracker.Contracts/ src/SpiritTracker.Contracts/
COPY src/SpiritTracker.Stats/ src/SpiritTracker.Stats/
RUN dotnet publish src/SpiritTracker.Stats/SpiritTracker.Stats.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8081 \
    DOTNET_gcServer=0
COPY --from=build /app .
USER $APP_UID
EXPOSE 8081
ENTRYPOINT ["dotnet", "SpiritTracker.Stats.dll"]
