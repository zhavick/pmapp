# Stage 1: Build Frontend (Core.Web + ReferencePlugin)
FROM node:20-alpine AS web-build
WORKDIR /src
COPY src/PluginSdk.Web ./src/PluginSdk.Web
COPY src/Core.Web ./src/Core.Web
WORKDIR /src/src/Core.Web
RUN npm ci && npm run build

WORKDIR /src
COPY samples/ReferencePlugin/frontend ./samples/ReferencePlugin/frontend
WORKDIR /src/samples/ReferencePlugin/frontend
RUN npm ci && npm run build

# Stage 2: Build Backend (.NET 8 Core.Api + ReferencePlugin)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS dotnet-build
WORKDIR /src
COPY PmApp.sln ./
COPY src/Plugin.Abstractions ./src/Plugin.Abstractions
COPY src/Core.Api ./src/Core.Api
COPY samples/ReferencePlugin ./samples/ReferencePlugin
COPY --from=web-build /src/samples/ReferencePlugin/frontend/index.es.js ./samples/ReferencePlugin/frontend/index.es.js

RUN dotnet publish src/Core.Api/Core.Api.csproj -c Release -o /app/publish --no-restore || \
    (dotnet restore src/Core.Api/Core.Api.csproj && dotnet publish src/Core.Api/Core.Api.csproj -c Release -o /app/publish)

RUN dotnet restore samples/ReferencePlugin/ReferencePlugin.csproj && \
    dotnet publish samples/ReferencePlugin/ReferencePlugin.csproj -c Release -o /app/plugins/ref

# Copy compiled React SPA into wwwroot
COPY --from=web-build /src/src/Core.Web/dist /app/publish/wwwroot

# Stage 3: Minimal Production Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=dotnet-build /app/publish ./
COPY --from=dotnet-build /app/plugins ./plugins

ENV ASPNETCORE_URLS=http://+:8080
ENV Plugins__Directory=/app/plugins
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -f http://localhost:8080/api/v1/health || exit 1

USER app
ENTRYPOINT ["dotnet", "Core.Api.dll"]
