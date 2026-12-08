ARG DOTNET_VERSION=10.0

# Built from the repo root (compose passes `context: .`): the central package versions are there.
# On the build machine's own platform: the output is portable (no runtime identifier), so an amd64
# image built on an arm64 Mac doesn't run the SDK under emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:$DOTNET_VERSION AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/PxWebAiSearch.Api/ src/PxWebAiSearch.Api/
RUN dotnet restore src/PxWebAiSearch.Api/PxWebAiSearch.Api.csproj
RUN dotnet publish src/PxWebAiSearch.Api/PxWebAiSearch.Api.csproj -c Release -o /App/out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:$DOTNET_VERSION
WORKDIR /App
# curl: the compose health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_URLS=http://+:5300
# Which build this is (GET /health).
ARG APP_VERSION=dev
ENV APP_VERSION=$APP_VERSION
COPY --from=build /App/out .
EXPOSE 5300
ENTRYPOINT ["dotnet", "PxWebAiSearch.Api.dll"]
