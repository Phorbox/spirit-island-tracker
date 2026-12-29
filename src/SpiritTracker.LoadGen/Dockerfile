# Build context is the repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/SpiritTracker.LoadGen/SpiritTracker.LoadGen.csproj src/SpiritTracker.LoadGen/
RUN dotnet restore src/SpiritTracker.LoadGen/SpiritTracker.LoadGen.csproj
COPY src/SpiritTracker.LoadGen/ src/SpiritTracker.LoadGen/
RUN dotnet publish src/SpiritTracker.LoadGen/SpiritTracker.LoadGen.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8082 \
    DOTNET_gcServer=0
COPY --from=build /app .
USER $APP_UID
EXPOSE 8082
ENTRYPOINT ["dotnet", "SpiritTracker.LoadGen.dll"]
