# search-api

The AI search plugin: a .NET service that PxWebApi forwards AI searches to. It reads the tables from PxWebApi's
public API, asks a chat model and the knowledge base, and answers with table codes. It knows nothing about how
PxWeb is hosted. Image: `ghcr.io/pinegrove-ai/pxweb-ai-search-api`, port 5300.

## How it works

```
PxWeb (browser) --GET /config--------------------------> PxWebApi: lists the ai-search plugin
PxWeb (browser) --GET /plugins/ai-search/search?query=..-> PxWebApi --> search-api GET /api/pxweb/search
```

**A search:**

1. **Intent.** A chat model turns the question into `{ query, keywords, breakdowns, frequency, years }`, with the
   language's prompt ([Prompts/](Prompts/)).
2. **Retrieval.** The knowledge base searches one record per table (title, subjects, descriptions, a digest of the
   values) with vectors and keywords, and reranks if it has a reranker.
3. **Tables.** Table codes come back in that order. When the question names years ("i 2025"), the same search also
   runs with the knowledge base filtering by each table's period, and the tables that cover those years go first:
   those the search found, in its order, then those only the filtered search found. The model picks the years, so
   this works in any language.

**Indexing.** search-api reads every table from PxWebApi (`GET /tables` and each table's metadata, in each
language), so PX files and CNMM work the same, and adds the optional [table metadata](#table-metadata). It builds
one catalogue per language and switches search to it only once it's ready; if anything fails, search keeps the old
one. `POST /api/reindex` updates PxWebApi's keyword index and AI search together, and is what whoever changes the
data should call. search-api also checks PxWebApi's table list every 5 minutes, but that only sees tables already in
PxWebApi's search index.

**Languages.** Each language has its own catalogue, and a search only reads the page's language. Danish has its own
prompt, tuned on 79 questions against Statistics Denmark's 2,307 tables; other languages share a general one. For
another language, add `search-intent.<language>.md`, and optionally `search-intent.<language>.fields.json` with
what the model is told about each field.

## Configuration

| Environment variable | |
|---|---|
| `PXWEBAPI_URL` | PxWebApi with its path, such as `https://pxweb.example.org/api/v2`. Required |
| `MODELS_BASE_URL`, `MODELS_API_KEY` | The models' OpenAI-compatible API, OpenAI's or your own, without `/v1`. Required |
| `KB_URL`, `KB_API_KEY`, `KB_FOLDER_ID` | The knowledge base, and the folder for the catalogues. Required |
| `PXWEBAPI_ADMIN_KEY` | Lets `/api/reindex` update PxWebApi's keyword index too |
| `REINDEX_KEY` | What `/api/reindex` wants in `X-Reindex-Key`. Unset, it refuses every call |
| `MODEL_LABEL` | The model name `GET /health` reports, which test tools record |
| `SEARCH_TEST_ROUTES` | `true`: search and health through PxWeb's address too, for the eval harness |

[appsettings.json](appsettings.json) has the rest, each overridable as `Section__Key`: the intent model
(`SearchIntentAgent`: its `Model`, and `EnableThinking` for Qwen-style models), indexing (`Indexing`, such as `CheckEveryMinutes`, 0 for `/api/reindex` only) and retrieval
(`Search`: passages, boosts, tables returned).

**Files:** `/App/State` says which catalogue is searched (keep it on a volume), and
`/App/Catalogue/table-metadata.json` is the optional table metadata.

### Table metadata

What AI search should know about the tables that PxWebApi doesn't, by table id, in `catalogue/table-metadata.json`
next to [compose.yml](../../compose.yml):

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

[compose.yml](../../compose.yml) runs search-api with the knowledge base, next to a PxWebApi with
plugins anywhere. Each release has it as `pxweb-ai-search-plugin-<version>.zip` with the images pinned. PxWebApi
and search-api must reach each other: search-api listens on `SEARCH_API_PORT` (5300) on `SEARCH_API_BIND`
(127.0.0.1 by default); the knowledge base has no ports. Both call the models: OpenAI's, or your own behind an
OpenAI-compatible API.

1. Copy [.env.example](../../.env.example) to `.env`. Fill in `PXWEBAPI_URL`, the models (`MODELS_*`), and the
   secrets (`openssl rand -hex 24` each).
2. Create the knowledge base's folder and key, and put the two lines it prints in `.env`:

   ```bash
   docker compose up -d --wait kb-api
   docker compose run --rm setup kb
   ```

3. Start, index and try a search:

   ```bash
   docker compose up -d --wait
   docker compose run --rm setup reindex
   docker compose run --rm setup search "Hvor mange kvinder bor i Sengeløse?"
   ```

4. Add AI search to PxWebApi's `appsettings.json` and restart it
   ([demo-stack/pxwebapi/appsettings.json](../../demo-stack/pxwebapi/appsettings.json) has a whole file):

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

   `Url` is search-api as PxWebApi reaches it, such as `http://ai-search.example.internal:5300/api/pxweb/`.

After new data, call `POST /api/reindex` with `REINDEX_KEY`. From a checkout, search-api's image is `:unpublished`:
build it with a git-ignored `compose.override.yml` next to `compose.yml`:

```yaml
services:
  search-api:
    image: pxweb-ai-search-api:dev
    build: { context: ., dockerfile: src/PxWebAiSearch.Api/Dockerfile }
```

So far, searches have only run in the demo stack, with PxWebApi next to search-api, not against a remote PxWebApi.

## Endpoints

Swagger UI is at `/swagger`.

| Endpoint | |
|---|---|
| `GET /api/pxweb/search` | The search PxWebApi forwards to |
| `POST /api/search` | The same search, called directly |
| `POST /api/reindex`, `GET /api/reindex` | Update both indexes, and follow the runs. Need `REINDEX_KEY` |
| `GET /health` | Health, with the model and settings |

## Search quality so far

On the 79 Danish questions, through the [search eval harness](https://github.com/PineGrove-AI/langfuse-search-eval-harness):
the right table was in the top 3 for 71–78% with OpenAI's models and no reranker, and 92–94% with self-hosted models
and a reranker on a GPU. To develop and test search-api, see [demo-stack/dev/](../../demo-stack/dev/README.md).
