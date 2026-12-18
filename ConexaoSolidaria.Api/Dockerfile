FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json .
COPY ConexaoSolidaria.Contracts/*.csproj ConexaoSolidaria.Contracts/
COPY ConexaoSolidaria.Api/*.csproj ConexaoSolidaria.Api/
RUN dotnet restore ConexaoSolidaria.Api
COPY ConexaoSolidaria.Contracts/ ConexaoSolidaria.Contracts/
COPY ConexaoSolidaria.Api/ ConexaoSolidaria.Api/
RUN dotnet publish ConexaoSolidaria.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ConexaoSolidaria.Api.dll"]
