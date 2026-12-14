# syntax=docker/dockerfile:1
# Gateway image. HTTP only on 8080: TLS ends at the reverse proxy (Traefik).
# Built by .github/workflows/cd.yml; locally:
#   docker build --secret id=github_token,env=GITHUB_TOKEN -t gamerscommunity/gateway .
# The token (read:packages) restores GamersCommunity.Core from GitHub Packages; it never lands in a layer.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY nuget.config Directory.Build.props stylecop.json .editorconfig ./
COPY Gateway/Gateway.csproj Gateway/
RUN --mount=type=secret,id=github_token,env=GITHUB_TOKEN \
    if [ -n "$GITHUB_TOKEN" ]; then \
      dotnet nuget update source github --configfile nuget.config \
        --username x-access-token --password "$GITHUB_TOKEN" --store-password-in-clear-text; \
    fi \
    && dotnet restore Gateway/Gateway.csproj \
    && rm -f nuget.config

COPY Gateway/ Gateway/
RUN dotnet publish Gateway/Gateway.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ARG VERSION=
LABEL org.opencontainers.image.title="gamerscommunity-gateway" org.opencontainers.image.version="${VERSION}"
ENV APP_VERSION="${VERSION}" \
    ASPNETCORE_ENVIRONMENT=Docker \
    ASPNETCORE_HTTP_PORTS=8080
WORKDIR /app
RUN chown app:app /app
COPY --from=build --chown=app:app /app/publish .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Gateway.dll"]
