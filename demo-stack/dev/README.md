# Development

The stack in `demo-stack/deploy/` is the one people run. Its `docker-compose.yml` has PxWeb and PxWebApi, and
includes AI search from the plugin's `compose.yml` at the repo root. For development it runs from this checkout,
with search-api and PxWebApi built from source (`compose.dev.yml`) and the other apps' ports open on this machine.

## Run it from source

You need Docker, and PX files: put some in `demo-stack/deploy/px/`, in folders for subjects (git-ignores them).

```bash
cat demo-stack/deploy/.env.example demo-stack/dev/.env.example > demo-stack/deploy/.env
cd demo-stack/deploy
docker compose build
./setup.sh
```

Setup asks for an OpenAI key, makes the secrets, starts everything and indexes the tables, as it does for anyone
(`demo-stack/deploy/README.md`). Without a key, use the stand-in (below). After changing the code:

```bash
docker compose up -d --build search-api
```

| What | Where |
|---|---|
| PxWeb | <http://localhost:8080> |
| search-api, with Swagger UI | <http://localhost:5300/swagger> |
| PxWebApi | <http://localhost:8081/api/v2> |
| The knowledge base's app | <http://localhost:3004> |
| LiteLLM, the knowledge base's API | `localhost:4000`, `localhost:5259` |

To run search-api on the host against the same stack, for calling it directly, give it the knowledge base's
key and folder from `demo-stack/deploy/.env` (the other keys are in `appsettings.Development.json`), and a port of its own:
PxWeb still uses the search-api in Docker, on 5300.

```bash
KB_API_KEY=<from demo-stack/deploy/.env> KB_FOLDER_ID=<from demo-stack/deploy/.env> dotnet run --project src/PxWebAiSearch.Api -- --urls http://localhost:5301
```

If one of those ports is taken on this machine, change its first number in `compose.dev.yml`.

To try other images of any service, name them in `demo-stack/deploy/docker-compose.override.yml` (git-ignored), and add
`:docker-compose.override.yml` to `COMPOSE_FILE`: with `COMPOSE_FILE` set, Docker doesn't read it by itself.

## Tests

```bash
dotnet test tests/PxWebAiSearch.Tests
```

## Stand-ins for the models

The stand-ins answer the way the real APIs do, and log what reached them. Their vectors are hashes, so search
results mean nothing: loading the tables and getting an answer do.

- **OpenAI** (`compose.mock-openai.yml`): add `:../dev/compose.mock-openai.yml` to `COMPOSE_FILE` in
  `demo-stack/deploy/.env`, and uncomment `OPENAI_BASE_URL` and `OPENAI_API_KEY` at its end. `docker compose logs
  mock-openai` shows `dimensions: 1024` on embeddings, a JSON-schema `response_format`, and no
  `chat_template_kwargs` on chat.
- **Rate limits**, with that stand-in: `MOCK_RATE_LIMIT_WINDOW=40` in `.env` refuses every embedding request
  after the first three for 40 s, `MOCK_RATE_LIMIT_EVERY=3` refuses every third, and `MOCK_NO_RETRY_AFTER=1`
  leaves out `Retry-After`. Then `docker compose run --rm setup reindex --fresh` should still complete.
- **Your own models** (`compose.mock-gateway.yml`): a LiteLLM gateway with vLLM's routes, and the stand-in as
  vLLM behind it, which refuses `dimensions` as vLLM does for bge-m3. The file says what to set in `.env`.

## A CNMM database to test with

`compose.cnmm.yml` adds a PostgreSQL with a made-up CNMM 2.4 database (`demo-stack/dev/cnmm/`): six invented tables in Danish
and English, in `cnmm`, and a second release with other numbers and one table more in `cnmm_next`. Add it to
`COMPOSE_FILE` and uncomment the CNMM lines at the end of `demo-stack/deploy/.env`, then run setup. It is loaded on the first
start; `docker compose down -v` starts it over.

A blue/green swap, which PxWebApi follows without a restart:

```bash
docker compose exec -T cnmm psql -U postgres -q -f /cnmm/swap.sql
docker compose run --rm setup reindex
```

Run both again to swap back. The database is on `localhost:5434` (user `postgres`, password `dev`).

To try [table metadata](../deploy/README.md#table-metadata) with it: from source, AI search reads `catalogue/` at
the repo root, not `demo-stack/deploy/catalogue/`.

```bash
mkdir -p catalogue && cp demo-stack/dev/table-metadata.sample.json catalogue/table-metadata.json
cd demo-stack/deploy && ./setup.sh reindex
```

For search quality, test against real tables: the 79 questions in the harness repo need Statistics Denmark's.

## Releasing

A tag such as `v1.2.3` on `main` runs `.github/workflows/release.yml`. It builds search-api and PxWebApi for
linux/amd64 and linux/arm64, pushes them to `ghcr.io/pinegrove-ai` and pins them in `compose.yml` and
`demo-stack/deploy/docker-compose.yml`. Then it checks that every image there has a version and a digest and
downloads for linux/amd64 and linux/arm64 without a login, and attaches two zips to the release:

- `pxweb-ai-search-<version>.zip`: `demo-stack/deploy/`, with the plugin's `compose.yml` next to
  `docker-compose.yml` as `ai-search.yml`, and its `litellm/` and `setup/`.
- `pxweb-ai-search-plugin-<version>.zip`: the plugin alone, `compose.yml` with its `.env.example`, `litellm/` and
  `setup/`.

To change another image, put its version and digest on its line: the digest for all its platforms
(`docker buildx imagetools inspect <image>:<version>`).

New packages on ghcr.io are private. Before the first release, check the two images and make them public, then
run the release's failed job again. A public package can't be made private again.
