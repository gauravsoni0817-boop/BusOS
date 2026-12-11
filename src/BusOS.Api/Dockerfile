FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/BusOS.Api/BusOS.Api.csproj", "src/BusOS.Api/"]
COPY ["src/BusOS.Contracts/BusOS.Contracts.csproj", "src/BusOS.Contracts/"]
COPY ["src/BusOS.Shared/BusOS.Shared.csproj", "src/BusOS.Shared/"]
RUN dotnet restore "src/BusOS.Api/BusOS.Api.csproj"
COPY . .
RUN dotnet publish "src/BusOS.Api/BusOS.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "BusOS.Api.dll"]
