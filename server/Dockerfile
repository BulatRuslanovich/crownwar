FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Warcrown.Online/Warcrown.Online.csproj Warcrown.Online/
COPY Warcrown.Relay/Warcrown.Relay.csproj Warcrown.Relay/
RUN dotnet restore Warcrown.Relay

COPY Warcrown.Online/ Warcrown.Online/
COPY Warcrown.Relay/ Warcrown.Relay/
RUN dotnet publish Warcrown.Relay -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 DOTNET_EnableDiagnostics=0
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Warcrown.Relay.dll"]
