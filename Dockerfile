FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY BoxingCoach.Web/BoxingCoach.Web.csproj BoxingCoach.Web/
RUN dotnet restore BoxingCoach.Web/BoxingCoach.Web.csproj
COPY BoxingCoach.Web/ BoxingCoach.Web/
RUN dotnet publish BoxingCoach.Web/BoxingCoach.Web.csproj --configuration Release --no-restore --output /out
RUN test -s /out/wwwroot/_framework/blazor.web.js \
    && test -s /out/BoxingCoach.Web.staticwebassets.endpoints.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out/ ./
USER root
ENTRYPOINT ["dotnet", "BoxingCoach.Web.dll"]
