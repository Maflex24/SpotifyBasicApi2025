# syntax=docker/dockerfile:1

# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SpotifyBasicApi2025.sln ./
COPY Frontend/Frontend.csproj Frontend/
RUN dotnet restore Frontend/Frontend.csproj

COPY Frontend/. ./Frontend/
WORKDIR /src/Frontend
RUN --mount=type=bind,target=/repository \
    GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=safe.directory GIT_CONFIG_VALUE_0=/repository \
    dotnet publish -c Release -o /app/publish -p:GitReleaseDirectory=/repository

# Final stage: serve static Blazor WASM via nginx
FROM nginx:alpine AS final
WORKDIR /usr/share/nginx/html
EXPOSE 80
# Copy published wwwroot to nginx html
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html

# Use custom nginx.conf with SPA fallback
COPY Frontend/nginx.conf /etc/nginx/conf.d/default.conf
# Default nginx CMD/ENTRYPOINT are fine


