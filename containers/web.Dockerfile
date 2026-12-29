FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ src/
RUN dotnet publish src/Accord.Web/Accord.Web.csproj -c Release -o /out /p:UseAppHost=false

FROM nginxinc/nginx-unprivileged:stable-alpine
COPY containers/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /out/wwwroot/ /usr/share/nginx/html/
EXPOSE 8080
