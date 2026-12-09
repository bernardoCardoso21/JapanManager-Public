FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/JapanManager.Web/JapanManager.Web.csproj", "src/JapanManager.Web/"]
RUN dotnet restore "src/JapanManager.Web/JapanManager.Web.csproj"
COPY . .
WORKDIR "/src/src/JapanManager.Web"
RUN dotnet build "./JapanManager.Web.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./JapanManager.Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER root
RUN mkdir -p /app/App_Data /app/backups && chown $APP_UID /app/App_Data /app/backups
USER $APP_UID
ENTRYPOINT ["dotnet", "JapanManager.Web.dll"]
