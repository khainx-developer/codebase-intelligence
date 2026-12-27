# Build context is the repository root (see docker-compose.yml).
# The Worker runs the TypeScript analyzer (Node) and clones repositories (git), so both go into the image.
# The runtime is the SDK image, not aspnet: the C# analyzer loads solutions with MSBuildWorkspace, which needs the SDK.
FROM node:22-bookworm-slim AS analyzer
WORKDIR /tool
COPY tools/typescript-analyzer/package.json tools/typescript-analyzer/package-lock.json ./
RUN npm ci
COPY tools/typescript-analyzer/ ./

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/CodebaseIntelligence.Worker/CodebaseIntelligence.Worker.csproj \
      -c Release -o /out

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS runtime
RUN apt-get update \
 && apt-get install -y --no-install-recommends git ca-certificates \
 && rm -rf /var/lib/apt/lists/*
COPY --from=analyzer /usr/local/ /usr/local/
WORKDIR /app
COPY --from=build /out .
COPY --from=analyzer /tool /app/tools/typescript-analyzer
ENV DOTNET_ENVIRONMENT=Production \
    TypeScriptAnalyzer__ToolDirectory=/app/tools/typescript-analyzer
VOLUME ["/app/data"]
ENTRYPOINT ["dotnet", "CodebaseIntelligence.Worker.dll"]
