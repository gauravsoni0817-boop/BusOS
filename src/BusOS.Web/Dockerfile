FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/BusOS.Web/BusOS.Web.csproj", "src/BusOS.Web/"]
COPY ["src/BusOS.Contracts/BusOS.Contracts.csproj", "src/BusOS.Contracts/"]
RUN dotnet restore "src/BusOS.Web/BusOS.Web.csproj"
COPY . .
RUN dotnet publish "src/BusOS.Web/BusOS.Web.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "BusOS.Web.dll"]
