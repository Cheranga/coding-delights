FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Packages.props ./
COPY src/Migrations.Common/Migrations.Common.csproj src/Migrations.Common/
COPY src/Inventory.Migrations/Inventory.Migrations.csproj src/Inventory.Migrations/
RUN dotnet restore src/Inventory.Migrations/Inventory.Migrations.csproj

COPY src/Migrations.Common/ src/Migrations.Common/
COPY src/Inventory.Migrations/ src/Inventory.Migrations/
RUN dotnet publish src/Inventory.Migrations/Inventory.Migrations.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Inventory.Migrations.dll"]
