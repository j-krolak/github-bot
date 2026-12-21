# Stage 1: Build Vue 3 + @eappflow/ui-shell frontend
FROM node:22-alpine AS frontend-build
WORKDIR /src/frontend
RUN npm install -g pnpm@12.23.0
COPY frontend/package.json frontend/pnpm-lock.yaml frontend/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY frontend/ ./
RUN pnpm build

# Stage 2: Build .NET 10 backend
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src/backend
COPY backend/GitHubReviewBot/GitHubReviewBot.csproj GitHubReviewBot/
RUN dotnet restore GitHubReviewBot/GitHubReviewBot.csproj
COPY backend/GitHubReviewBot/ GitHubReviewBot/
RUN dotnet publish GitHubReviewBot/GitHubReviewBot.csproj -c Release -o /app/publish --no-restore

# Stage 3: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV DATABASE_PATH=/data/github-bot.db

RUN mkdir -p /data
COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot

VOLUME ["/data"]
EXPOSE 8080

ENTRYPOINT ["dotnet", "GitHubReviewBot.dll"]
