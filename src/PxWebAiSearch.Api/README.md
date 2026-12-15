# search-api

The AI search plugin: a .NET service (FastEndpoints) that PxWebApi forwards AI searches to. It knows nothing
about PxWeb's hosting: it reads the tables from PxWebApi's public API, asks a chat model and the knowledge base,
and answers with table codes. Its image is `ghcr.io/pinegrove-ai/pxweb-ai-search-api`, on port 5300.

## How it works

```
PxWeb (browser) --GET /config---------------------------------> PxWebApi: lists the ai-search plugin
PxWeb (browser) --GET /plugins/ai-search/search?query=..------> PxWebApi --> search-api GET /api/pxweb/search
```

**A search:**

1. **Intent.** One call to a chat model turns the question into `{ query, keywords, breakdowns, frequency, years }`, as
   JSON. The prompt is the language's ([Prompts/](Prompts/)).
2. **Retrieval.** The query and keywords go to the knowledge base, which searches one record per table (title,
   subjects, descriptions, a digest of the values) with vectors and keywords, and reranks if it has a reranker.
3. **Tables.** The table codes are read from the results in order. Tables whose period can't cover a year the
   intent names ("i 2025") move down. The model picks the years, so this works in any language; only a year
   written in the question counts.

**Indexing.** search-api reads the tables from PxWebApi's public API (`GET /tables` and each table's metadata,
in every language PxWebApi serves), so it works the same with PX files and any CNMM database. An optional
[table metadata file](#table-metadata) adds view counts and descriptions written for search. `POST /api/reindex` brings both PxWebApi's keyword index and AI search up to date after new
data: it reads every table, builds each language's catalogue, and switches search to it once it is ready. If
anything fails, search goes on with the old one. Without a call, search-api checks PxWebApi's table list every
5 minutes. There is no schedule: whatever changes the data calls `/reindex`.

**Languages.** Each language PxWebApi serves gets its own catalogue, and a search reads the page's language
only. Danish has its own prompt, tuned on 79 questions against Statistics Denmark's 2,307 tables. Other
languages share a general prompt; add `search-intent.<language>.md` for another, and optionally a
`search-intent.<language>.fields.json` with what the model is told about each field of the intent. The intent and
the code are the same in every language: only these files are a language's.

## Configuration

**Environment variables:**

| Setting | |
|---|---|
| `PXWEBAPI_URL` | PxWebApi with its path, such as `https://pxweb.example.org/api/v2`. Required |
| `PXWEBAPI_ADMIN_KEY` | PxWebApi's admin key. Without it, `/api/reindex` updates AI search but not PxWebApi's keyword index |
| `MODELS_BASE_URL`, `MODELS_API_KEY` | The LiteLLM router. It routes `search-intent` to a chat model ([litellm/](../../litellm/)). Required |
| `KB_URL`, `KB_API_KEY`, `KB_FOLDER_ID` | The knowledge base, without a path, and the folder AI search keeps its catalogues in. Required |
| `REINDEX_KEY` | What `POST /api/reindex` wants in `X-Reindex-Key`. Unset, it refuses every call |
| `MODEL_LABEL` | The model's name in `GET /health`, which test tools record with each run |
| `SEARCH_TEST_ROUTES` | `true`: search and health through PxWeb's address too, for the search eval harness |

**[appsettings.json](appsettings.json)** has the rest, each overridable as `Section__Key`:

- `SearchIntentAgent`: the model's route name, temperature and output limit, and `EnableThinking` for models
  that take it (OpenAI refuses it).
- `Indexing`: how often to check PxWebApi's table list (`CheckEveryMinutes`, 0 for `/reindex` only), how often
  to read everything again, and metadata requests at once.
- `Search`: passages to ask the knowledge base for, boosts, tables to return, and whether to move down tables
  outside a named year.

**Files:**

- `/App/State`: which of the knowledge base's catalogues is searched. Keep it on a volume.
- `/App/Catalogue/table-metadata.json`: optional, see below.

### Table metadata

What AI search should know about the tables that PxWebApi doesn't. Put it in `catalogue/table-metadata.json` next
to [compose.yml](../../compose.yml), by table id:

```json
{ "FOLK1A": { "views": 45728, "semantic_description": { "da": "Folketal i hver kommune ...", "en": "..." } } }
```

- `views`: how often the table is viewed. Search favours popular tables.
- `semantic_description`: per language, what the table measures in the words people use. Up to 1000 characters.
- Any table may have either or neither, and other fields are ignored.
- After changing it, call `/api/reindex`. If the file isn't valid JSON, the update fails and search goes on as before.

PxWebApi's own table description (a PX file's `DESCRIPTION`, CNMM's `MenuSelection.Description`) is used too.
The file replaces `table-views.csv`, which is no longer read.

## Running the plugin

[compose.yml](../../compose.yml) at the repo root runs AI search on its own, next to a PxWebApi with plugins
anywhere: search-api, the LiteLLM router ([litellm/](../../litellm/)) and the knowledge base (`kb-api`, `kb-web`,
`kb-postgres`, `kb-seaweedfs`). The demo stack includes the same file. Each release also has it as
`pxweb-ai-search-plugin-<version>.zip`, with search-api's image pinned; from the checkout, search-api's image is
`:unpublished`, so build it with a `compose.override.yml` (below).

PxWebApi and search-api call each other, so each must reach the other: PxWebApi forwards searches to search-api,
and search-api reads PxWebApi's tables. search-api's port is `SEARCH_API_PORT` (5300), on `SEARCH_API_BIND`
(127.0.0.1 unless you change it). The knowledge base and LiteLLM have no ports of their own.

1. Copy [.env.example](../../.env.example) to `.env`, and fill in `PXWEBAPI_URL`, the models (an OpenAI key, or
   your own gateway) and the secrets (`openssl rand -hex 24` for each; `LITELLM_MASTER_KEY` starts with `sk-`).
2. Make the knowledge base's folder and API key, and put the two lines it prints in `.env`:

   ```bash
   docker compose up -d --wait kb-api
   docker compose run --rm setup kb
   ```

3. Start everything, index PxWebApi's tables, and try a search:

   ```bash
   docker compose up -d --wait
   docker compose run --rm setup reindex
   docker compose run --rm setup search "Hvor mange kvinder bor i Sengeløse?"
   ```

4. Add AI search to PxWebApi (below), and restart it. PxWeb 2 then shows the search mode toggle.

After new data, call `POST /api/reindex` with `REINDEX_KEY`, or `docker compose run --rm setup reindex`. To build
search-api from the checkout, make `compose.override.yml` next to `compose.yml` (git-ignored), which Docker reads
by itself:

```yaml
services:
  search-api:
    image: pxweb-ai-search-api:dev
    build: { context: ., dockerfile: src/PxWebAiSearch.Api/Dockerfile }
```

**PxWebApi's settings:** add AI search to the `Plugins` section of its `appsettings.json`, with search-api's
address ([demo-stack/pxwebapi/appsettings.json](../../demo-stack/pxwebapi/appsettings.json) has the whole file):

```json
"Plugins": [
  {
    "Name": "ai-search",
    "Url": "http://search-api:5300/api/pxweb/",
    "Enabled": true,
    "TimeoutSeconds": 30,
    "Labels": { "en": "AI search", "da": "AI-søgning" },
    "Capabilities": [{ "Type": "tableSearch", "Path": "search" }]
  }
]
```

With PxWebApi on another machine, `Url` is search-api's address as PxWebApi reaches it, such as
`http://ai-search.example.internal:5300/api/pxweb/`. The plugin's compose file has been started on its own, but
searches have only been run in the demo stack, with PxWebApi next to search-api: not yet against a remote
PxWebApi.

## Endpoints

Swagger UI is at `/swagger`.

| Endpoint | |
|---|---|
| `GET /api/pxweb/search` | The search PxWebApi forwards to |
| `POST /api/search` | The same search, called directly |
| `POST /api/reindex`, `GET /api/reindex` | Update both indexes, and follow the runs. Need `REINDEX_KEY` |
| `GET /health` | Health, with the model and settings |

## Running and testing it

- On its own: [Running the plugin](#running-the-plugin).
- In the demo stack, built from this checkout: [demo-stack/dev/README.md](../../demo-stack/dev/README.md).
- On the host, against that stack: `dotnet run --project src/PxWebAiSearch.Api`, with the settings in
  [appsettings.Development.json](appsettings.Development.json) and the knowledge base's key and folder.
- Unit tests: `dotnet test tests/PxWebAiSearch.Tests`.

**Search quality so far:** with OpenAI's models and no reranker, the right table was in the top 3 for 71–78% of
the 79 Danish questions, depending on the run. With self-hosted models and a reranker on a GPU, 92–94%. The
questions run through the [Langfuse search eval harness](https://github.com/PineGrove-AI/langfuse-search-eval-harness).
