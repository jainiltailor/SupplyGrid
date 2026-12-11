FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore first, so packages are only downloaded again when the project file changes.
COPY global.json ./
COPY src/SupplyGrid.Api/SupplyGrid.Api.csproj src/SupplyGrid.Api/
RUN dotnet restore src/SupplyGrid.Api/SupplyGrid.Api.csproj

COPY src/SupplyGrid.Api/ src/SupplyGrid.Api/
RUN dotnet publish src/SupplyGrid.Api/SupplyGrid.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupplyGrid.Api.dll"]
