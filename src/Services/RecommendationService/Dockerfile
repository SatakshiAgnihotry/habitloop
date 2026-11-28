# Recommendation Service image. Build context is the REPOSITORY ROOT (it needs src/Shared):
#   docker build -f src/Services/RecommendationService/Dockerfile -t habitloop/recommendation-service .
# docker compose does this for you.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 1) Restore first (cached until a .csproj or the central package list changes)
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/HabitLoop.Contracts/HabitLoop.Contracts.csproj src/Shared/HabitLoop.Contracts/
COPY src/Shared/HabitLoop.Shared/HabitLoop.Shared.csproj src/Shared/HabitLoop.Shared/
COPY src/Services/RecommendationService/RecommendationService.csproj src/Services/RecommendationService/
RUN dotnet restore src/Services/RecommendationService/RecommendationService.csproj

# 2) Build and publish
COPY src/Shared/ src/Shared/
COPY src/Services/RecommendationService/ src/Services/RecommendationService/
RUN dotnet publish src/Services/RecommendationService/RecommendationService.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
# Run as the image's built-in non-root user
USER $APP_UID
ENTRYPOINT ["dotnet", "HabitLoop.RecommendationService.dll"]
