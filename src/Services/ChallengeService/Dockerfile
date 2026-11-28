# Challenge Service image. Build context is the REPOSITORY ROOT (it needs src/Shared):
#   docker build -f src/Services/ChallengeService/Dockerfile -t habitloop/challenge-service .
# docker compose does this for you.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 1) Restore first (cached until a .csproj or the central package list changes)
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/HabitLoop.Contracts/HabitLoop.Contracts.csproj src/Shared/HabitLoop.Contracts/
COPY src/Shared/HabitLoop.Shared/HabitLoop.Shared.csproj src/Shared/HabitLoop.Shared/
COPY src/Services/ChallengeService/ChallengeService.csproj src/Services/ChallengeService/
RUN dotnet restore src/Services/ChallengeService/ChallengeService.csproj

# 2) Build and publish
COPY src/Shared/ src/Shared/
COPY src/Services/ChallengeService/ src/Services/ChallengeService/
RUN dotnet publish src/Services/ChallengeService/ChallengeService.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
# Run as the image's built-in non-root user
USER $APP_UID
ENTRYPOINT ["dotnet", "HabitLoop.ChallengeService.dll"]
