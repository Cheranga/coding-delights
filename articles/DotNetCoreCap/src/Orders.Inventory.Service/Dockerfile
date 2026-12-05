FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Packages.props ./
COPY src/Orders.Contracts/Orders.Contracts.csproj src/Orders.Contracts/
COPY src/Orders.Inventory.Service/Orders.Inventory.Service.csproj src/Orders.Inventory.Service/
RUN dotnet restore src/Orders.Inventory.Service/Orders.Inventory.Service.csproj

COPY src/Orders.Contracts/ src/Orders.Contracts/
COPY src/Orders.Inventory.Service/ src/Orders.Inventory.Service/
RUN dotnet publish src/Orders.Inventory.Service/Orders.Inventory.Service.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Orders.Inventory.Service.dll"]
