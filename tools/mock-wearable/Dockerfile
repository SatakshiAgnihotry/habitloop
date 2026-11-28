# Mock Wearable CLI image. Build context is the REPOSITORY ROOT. Usually run through compose:
#   docker compose run --rm mock-wearable --partner-user mw-3f9a1c
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/HabitLoop.Contracts/HabitLoop.Contracts.csproj src/Shared/HabitLoop.Contracts/
COPY tools/mock-wearable/MockWearable.csproj tools/mock-wearable/
RUN dotnet restore tools/mock-wearable/MockWearable.csproj
COPY src/Shared/HabitLoop.Contracts/ src/Shared/HabitLoop.Contracts/
COPY tools/mock-wearable/ tools/mock-wearable/
RUN dotnet publish tools/mock-wearable/MockWearable.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "mock-wearable.dll"]
