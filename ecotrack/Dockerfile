# API image. Build from the ecotrack/ folder: docker build -t ecotrack-api .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY EcoTrack.sln ./
COPY src/EcoTrack.Api/EcoTrack.Api.csproj src/EcoTrack.Api/
COPY tests/EcoTrack.Tests/EcoTrack.Tests.csproj tests/EcoTrack.Tests/
RUN dotnet restore
COPY src/ src/
RUN dotnet publish src/EcoTrack.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "EcoTrack.Api.dll"]
