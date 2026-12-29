FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ src/
RUN dotnet publish src/Accord.Api/Accord.Api.csproj -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Development \
    PublicStatus__OutputDirectory=/var/lib/accord/public-status
RUN mkdir -p /var/lib/accord/public-status && chown -R "$APP_UID" /var/lib/accord
COPY --from=build /out/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Accord.Api.dll"]
