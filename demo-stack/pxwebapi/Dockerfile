# PxWebApi (PineGrove-AI/PxWebApi, with plugins) as the stack runs it. Built from the repo root. There is
# no code of ours in it: AI search is a plugin PxWebApi forwards to over HTTP, search-api's /api/pxweb/,
# enabled by the Plugins section of appsettings.json.
#
# The config in demo-stack/pxwebapi/ is built in. There are no tables in it: the stack mounts its PX files at
# /app/wwwroot/Database, where PxWebApi also writes its menu, or uses a CNMM database.
#
# The base is the fork's published image, a release of its pinegrove branch: plugins, and CNMM databases in
# PostgreSQL. Source: PineGrove-AI/PxWebApi 48575ccc47fffb00631e8e38f26571bc9a2cabe2.
ARG PXWEBAPI_IMAGE=ghcr.io/pinegrove-ai/pxwebapi:pinegrove-2.8.0.1@sha256:7abd9b5eadfb1de8ec163c9cf9232fb474435e992e126b6c5cf50bf06ebfc692

FROM ${PXWEBAPI_IMAGE}
# start.sh builds PxWebApi's menu and search index before the container reports healthy (see
# demo-stack/deploy/docker-compose.yml); it uses curl, which the image doesn't have. The image's own sample database
# (Swedish tables) is taken out. PxWebApi writes its menu into the database folder, its search index there or
# into SearchIndex, and its admin controllers' state into ControllerStates.
USER root
RUN apk add --no-cache curl \
    && rm -rf /app/wwwroot/Database \
    && mkdir -p /app/wwwroot/Database /app/wwwroot/SearchIndex \
    && chown "$APP_UID" /app/wwwroot/ControllerStates /app/wwwroot/Database /app/wwwroot/SearchIndex
USER $APP_UID
COPY --chmod=755 demo-stack/pxwebapi/start.sh /app/start.sh
# start.sh writes SqlDb.config from the CNMM_* settings.
COPY --chown=$APP_UID demo-stack/pxwebapi/SqlDb.config /app/
COPY demo-stack/pxwebapi/appsettings.json /app/
ENTRYPOINT ["/app/start.sh"]
