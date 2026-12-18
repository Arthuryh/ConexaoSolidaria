FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json .
COPY ConexaoSolidaria.Contracts/*.csproj ConexaoSolidaria.Contracts/
COPY ConexaoSolidaria.Worker/*.csproj ConexaoSolidaria.Worker/
RUN dotnet restore ConexaoSolidaria.Worker
COPY ConexaoSolidaria.Contracts/ ConexaoSolidaria.Contracts/
COPY ConexaoSolidaria.Worker/ ConexaoSolidaria.Worker/
RUN dotnet publish ConexaoSolidaria.Worker -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ConexaoSolidaria.Worker.dll"]
