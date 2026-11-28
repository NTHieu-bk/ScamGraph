FROM node:22-alpine AS web-build
WORKDIR /web
COPY src/scamgraph-web/package*.json ./
RUN npm ci
COPY src/scamgraph-web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
WORKDIR /src
COPY ScamGraph.sln ./
COPY src/ScamGraph.Api/ScamGraph.Api.csproj src/ScamGraph.Api/
RUN dotnet restore src/ScamGraph.Api/ScamGraph.Api.csproj
COPY src/ScamGraph.Api/ src/ScamGraph.Api/
RUN dotnet publish src/ScamGraph.Api/ScamGraph.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=api-build /app/publish ./
COPY --from=web-build /web/dist ./wwwroot
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "ScamGraph.Api.dll"]
