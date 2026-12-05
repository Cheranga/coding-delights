FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Packages.props ./
COPY src/Migrations.Common/Migrations.Common.csproj src/Migrations.Common/
COPY src/Orders.Migrations/Orders.Migrations.csproj src/Orders.Migrations/
RUN dotnet restore src/Orders.Migrations/Orders.Migrations.csproj

COPY src/Migrations.Common/ src/Migrations.Common/
COPY src/Orders.Migrations/ src/Orders.Migrations/
RUN dotnet publish src/Orders.Migrations/Orders.Migrations.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Orders.Migrations.dll"]
