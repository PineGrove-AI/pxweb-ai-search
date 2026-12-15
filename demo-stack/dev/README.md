# Development

Runs the [demo stack](../deploy/README.md) from this checkout, with search-api and PxWebApi built from source
(`compose.dev.yml`) and the other apps' ports open on this machine. Setup and everything else work as the deploy
README describes.

## Run it from source

You need Docker, and tables: PX files in `demo-stack/deploy/px/` (git-ignored), or the
[CNMM test database](#a-cnmm-database-to-test-with).

```bash
cat demo-stack/deploy/.env.example demo-stack/dev/.env.example > demo-stack/deploy/.env
cd demo-stack/deploy
docker compose build
./setup.sh
```

Without an OpenAI key, use a [stand-in](#stand-ins-for-the-models). After changing the code:
`docker compose up -d --build search-api`.

| What | Where |
|---|---|
| PxWeb | <http://localhost:8080> |
| search-api, with Swagger UI | <http://localhost:5300/swagger> |
| PxWebApi | <http://localhost:8081/api/v2> |
| The knowledge base's app | <http://localhost:3004> |
| LiteLLM, the knowledge base's API | `localhost:4000`, `localhost:5259` |

If a port is taken, change it in a git-ignored `demo-stack/deploy/docker-compose.override.yml` and add
`:docker-compose.override.yml` to `COMPOSE_FILE` in `.env` (with `COMPOSE_FILE` set, Docker doesn't read it by
itself). The same file can swap in other images.

**Table metadata:** from source, the stack reads `catalogue/` at the repo root, not `demo-stack/deploy/catalogue/`.

**search-api on the host**, against the same stack (PxWeb keeps using the one in Docker):

```bash
KB_API_KEY=<from demo-stack/deploy/.env> KB_FOLDER_ID=<from demo-stack/deploy/.env> dotnet run --project src/PxWebAiSearch.Api -- --urls http://localhost:5301
```

The other keys are in `appsettings.Development.json`.

## Tests

```bash
dotnet test tests/PxWebAiSearch.Tests
```

For search quality, use real tables: the eval harness's 79 questions need Statistics Denmark's.

## Stand-ins for the models

They answer like the real APIs and log what reached them. Their vectors are hashes, so results mean nothing, but
indexing and searching work.

- **OpenAI** (`compose.mock-openai.yml`): add `:../dev/compose.mock-openai.yml` to `COMPOSE_FILE` and uncomment
  `OPENAI_BASE_URL` and `OPENAI_API_KEY` at the end of `.env`.
- **Rate limits** with that stand-in: `MOCK_RATE_LIMIT_WINDOW=40` refuses embeddings after the first three for
  40 s, `MOCK_RATE_LIMIT_EVERY=3` refuses every third, `MOCK_NO_RETRY_AFTER=1` leaves out `Retry-After`.
  `docker compose run --rm setup reindex --fresh` should still complete.
- **Your own models** (`compose.mock-gateway.yml`): a LiteLLM gateway in front of the stand-in acting as vLLM. The
  file says what to set.

## A CNMM database to test with

`compose.cnmm.yml` adds PostgreSQL with a made-up CNMM 2.4 database (`cnmm/`): six tables in Danish and English,
and a second release with other numbers and one more table, to swap to. Add it to `COMPOSE_FILE` and uncomment the
CNMM lines at the end of `.env`, then run setup. `docker compose down -v` starts it over. It's on `localhost:5434`
(user `postgres`, password `dev`).

```bash
docker compose exec -T cnmm psql -U postgres -q -f /cnmm/swap.sql   # blue/green swap; again to swap back
docker compose run --rm setup reindex
```

Sample table metadata for its tables:

```bash
mkdir -p catalogue && cp demo-stack/dev/table-metadata.sample.json catalogue/table-metadata.json   # from the repo root
cd demo-stack/deploy && ./setup.sh reindex
```

## Releasing

A tag such as `v1.2.3` on `main` runs `.github/workflows/release.yml`: it builds search-api and PxWebApi for
linux/amd64 and linux/arm64, pushes them to `ghcr.io/pinegrove-ai`, pins them in `compose.yml` and
`demo-stack/deploy/docker-compose.yml`, checks that every image is pinned and public, and attaches two zips:

- `pxweb-ai-search-<version>.zip`: `demo-stack/deploy/`, with the plugin's `compose.yml` as `ai-search.yml`.
- `pxweb-ai-search-plugin-<version>.zip`: the plugin alone.

To change another image, pin its version and its digest for all platforms (`docker buildx imagetools inspect
<image>:<version>`). New ghcr.io packages are private: before the first release, make the two images public and
rerun the failed job. A public package can't be made private again.
