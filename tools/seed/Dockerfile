# Seed (demo data) image. Build context is the REPOSITORY ROOT. Usually run through compose:
#   docker compose run --rm seed
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/HabitLoop.Contracts/HabitLoop.Contracts.csproj src/Shared/HabitLoop.Contracts/
COPY tools/seed/Seed.csproj tools/seed/
RUN dotnet restore tools/seed/Seed.csproj
COPY src/Shared/HabitLoop.Contracts/ src/Shared/HabitLoop.Contracts/
COPY tools/seed/ tools/seed/
RUN dotnet publish tools/seed/Seed.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "seed.dll"]
