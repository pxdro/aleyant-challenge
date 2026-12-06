FROM node:24-bookworm-slim AS web
WORKDIR /src
COPY src/Catalog.Web/package.json src/Catalog.Web/package-lock.json ./
RUN npm ci
COPY src/Catalog.Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/Catalog.Api/Catalog.Api.csproj ./
RUN dotnet restore
COPY src/Catalog.Api/ ./
RUN dotnet publish --configuration Release --no-restore --output /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /publish/ ./
COPY --from=web /src/dist/ ./wwwroot/
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Catalog.Api.dll"]
