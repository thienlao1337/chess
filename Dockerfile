# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Chess.Engine/Chess.Engine.csproj src/Chess.Engine/
COPY src/Chess.Web/Chess.Web.csproj src/Chess.Web/
RUN dotnet restore src/Chess.Web
COPY src/ src/
RUN dotnet publish src/Chess.Web -c Release -o /out --no-restore && mkdir /data

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
COPY --from=build --chown=$APP_UID /data /data
ENV ASPNETCORE_HTTP_PORTS=8080 ConnectionStrings__Chess="Data Source=/data/chess.db"
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Chess.Web.dll"]
