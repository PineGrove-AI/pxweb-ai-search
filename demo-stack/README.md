# PxWeb with AI search

PxWeb 2 with AI search next to its keyword search: ask in plain language ("Hvor mange kvinder bor i Sengeløse?")
and get the tables that answer it. Everything runs in Docker on Windows, macOS or Linux; only the language models
are outside, at OpenAI or your own. PxWeb 2 and PxWebApi come from PineGrove's forks for now, which add the plugin
system AI search uses. Source: [PineGrove-AI/pxweb-ai-search](https://github.com/PineGrove-AI/pxweb-ai-search).

| You choose | With | |
|---|---|---|
| The data: PX files, or a CNMM database in PostgreSQL | `DATA_SOURCE` | [Your own PX files](#your-own-px-files), [A CNMM database](#a-cnmm-database) |
| View counts and descriptions for AI search (optional) | `catalogue\table-metadata.json` | [Table metadata](#table-metadata) |
| The languages | `LANGUAGES` | [Several languages](#several-languages) |
| The models: OpenAI's, or your own | `MODELS` | [The models](#the-models) |
| Where the images come from | `GHCR`, `DOCKER_HUB` | [Images](#images) |

There are no tables in this folder: bring PX files or a CNMM database. After new data, **something has to call
`/reindex`** ([Updating search](#updating-search)); nothing does it on a schedule.

## What it needs

- **8 GB RAM** and **15 GB free disk**, on x86-64 or ARM64.
- **Docker:** Docker Desktop on Windows 10/11 (with WSL 2) or macOS, or Docker Engine 25+ with the Compose plugin
  2.23.1+ on Linux. Docker Desktop needs a paid subscription in larger organisations; Rancher Desktop (dockerd
  engine) is an alternative.
- **Access to the image registries** ([Images](#images)). The first download is a few GB.
- **An OpenAI API key**, or your own models behind an OpenAI-compatible gateway.

## Start it

Unpack the zip to a short local path, such as `C:\pxweb-ai-search`. On Windows, first choose **Unblock** in the
zip's Properties if it's there. Put your PX files in `px\`, or have your CNMM database's address and login ready.

| Windows | macOS | Linux |
|---|---|---|
| Start Docker Desktop, double-click **`setup.cmd`** | Start Docker Desktop, run **`./setup.sh`** | Run **`./setup.sh`** as a user who may use Docker |

`setup.cmd` and `./setup.sh` take the same commands, such as `setup.cmd reindex`.

The first start asks where the tables are and which models to use, and checks both. Everything else has a
default in `.env`, which setup makes from `.env.example`; to change something first, such as the languages, copy
`.env.example` to `.env` and edit it, and setup asks nothing. Then it downloads the images, indexes and embeds the
tables (a few minutes, and a few cents at OpenAI per few thousand tables), runs a test search, and shows PxWeb's
address: <http://localhost:8080>. Choose *AI-søgning* in the search mode toggle.

Later starts show what runs and a menu. **After changing `.env`, run setup again**: it updates the index if the
data or languages changed, and embeds everything again if the embedding model changed. Without a terminal, setup
just starts and checks everything. Docker starts the stack again after a restart.

## Updating search

One call updates both keyword search and AI search, with `REINDEX_KEY` from `.env`:

```bash
curl -X POST -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex   # start a run
curl -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex           # follow it
```

A run is done when it's in `finished` with `state` `completed`. If it fails, search keeps the old index, so check
the state. On a server, use `PUBLIC_URL` with `/reindex`. Unchanged languages aren't embedded again: 2,307 tables
took about a minute and a half on our test machine.

- **Call it after every data change**: each database swap, each time new PX files are in place. Until the run is
  done, search shows the old tables. A call during a run is queued.
- **`setup.cmd reindex`** does the same, but restarts PxWebApi first (PxWeb is down meanwhile). Use it by hand, and
  with PX files after adding a language's first file or removing its last.

AI search also checks for changes every 5 minutes (`INDEX_CHECK_EVERY_MINUTES`), but that only sees tables already in
PxWebApi's search index, so it doesn't replace the call.

## Your own PX files

With `DATA_SOURCE=PX` (the default), the tables are the PX files in `px\`.

1. Put them there, in folders for subjects. A folder's name in PxWeb is the text in its `Alias_da.txt`
   (`Alias_vi.txt` and so on), in UTF-8.
2. [Update search](#updating-search). Don't change files while it runs.

A table's id is the file's `TABLEID` or `MATRIX`. A file that can't be read is named in `pxweb-api`'s log and left out.

## A CNMM database

Choose it in setup (first start, or *Change the data* in the menu), which checks the connection. Or set
`DATA_SOURCE=CNMM` and the `CNMM_*` settings in `.env` and run setup. `CNMM_OPTIONS` takes anything else, such as
`SSL Mode=Require`.

- **The address as Docker reaches it**: `host.docker.internal` for a database on the same machine with Docker
  Desktop, otherwise its name or IP. `localhost` is the container itself.
- **A login** that can read the CNMM and data tables and make temporary tables (`TEMPORARY`). A read-only replica
  doesn't work.
- `DatabaseName` in `DataStorage` is the data tables' schema, in the same database.

### Swapping it (blue/green)

`CNMM_HOST` can be an address you move to a new database. PxWebApi needs no restart:

1. Make the new database ready, then move the address to it. Old and new need the same schema name, users and passwords.
2. **Call `/reindex`** after every swap.
3. Keep the old database up for at least 10 seconds.

PxWebApi keeps each connection for 5 seconds (`CNMM_CONNECTION_SECONDS`), and `/reindex` waits 10
(`INDEX_SETTLE_SECONDS`, which must be longer) before it reads again. If the address is a DNS name, use a low TTL or
raise `INDEX_SETTLE_SECONDS`. Until the run is done, search shows the old tables.

## Table metadata

Optional, for PX files and CNMM alike: `catalogue\table-metadata.json` tells AI search how often each table is
viewed and what it is about, in the words people search with. Any table may have either or neither.

```json
{ "FOLK1A": { "views": 45728, "semantic_description": { "da": "Folketal i hver kommune ...", "en": "..." } } }
```

After changing it, [update search](#updating-search). The rules are in the
[search-api README](https://github.com/PineGrove-AI/pxweb-ai-search/blob/main/src/PxWebAiSearch.Api/README.md#table-metadata).
`table-views.csv` from earlier versions is no longer read: move its view counts here.

## Several languages

List the languages in `.env`, the default first, and run setup: `LANGUAGES=da:Dansk,vi:Tiếng Việt`.

- **PX files:** one file per language with the same table id, or one file with several languages.
- **CNMM:** the first language is the database's main one. For the others, give their table name endings:
  `CNMM_LANGUAGE_SUFFIXES=vi:VI` for tables such as `MAINTABLE_VI` (several separated by commas).

A language without tables is left out. Each language has its own AI search index, so a Vietnamese page only finds
Vietnamese tables. AI search works in any language but is only tuned for Danish.

## The models

All model calls go through the stack's LiteLLM. Change them in setup's menu, or in `.env` and run setup.

- **`MODELS=openai`** (default): `OPENAI_API_KEY`, `OPENAI_CHAT_MODEL`, `OPENAI_EMBEDDING_MODEL`
  (`text-embedding-3-large` or `-small`). `OPENAI_BASE_URL` for another OpenAI-compatible service.
- **`MODELS=gateway`**: your own models behind an OpenAI-compatible gateway. Set `GATEWAY_URL` (ending in `/v1`,
  not `localhost`: it's called from a container) and `GATEWAY_API_KEY`. Model names default to `chat`, `embedding`
  and `rerank` (`GATEWAY_*_MODEL`). The embedding model must give 1,024 numbers, as bge-m3 does.

LiteLLM's settings are in `litellm/`. **Changing the embedding model** embeds every table again, which setup does
when the model, address or `MODELS` changes; run `setup.cmd reindex --fresh` if the gateway swaps the model under
the same name. **Reranking** needs a gateway: OpenAI has no reranker, so with `MODELS=openai` the knowledge base logs
`KB rerank failed; falling back to retrieval order` on every search. That's expected.

### Behind a web proxy

With OpenAI, only LiteLLM calls the internet. If setup stops at "AI search index" and `docker compose logs litellm`
shows connection or `CERTIFICATE_VERIFY_FAILED` errors, create `docker-compose.override.yml` next to
`docker-compose.yml` with what applies, and run setup:

```yaml
services:
  litellm:
    environment:
      HTTPS_PROXY: http://proxy.example.local:8080   # a proxy to reach api.openai.com
      NO_PROXY: localhost,127.0.0.1
      SSL_CERT_FILE: /certs/proxy-root-ca.pem        # a proxy that inspects TLS: its root certificate in certs\
      REQUESTS_CA_BUNDLE: /certs/proxy-root-ca.pem
    volumes:
      - ./certs:/certs:ro
```

## Testing search quality

The [search eval harness](https://github.com/PineGrove-AI/langfuse-search-eval-harness) asks a set of questions
with known answers and records each run in Langfuse. It's an add-on with its own setup. Set
`SEARCH_TEST_ROUTES=true` in `.env` and run setup, then point it at:

```
SEARCH_API_URL=http://<PxWeb's address>/search-api/search
SEARCH_API_HEALTH_URL=http://<PxWeb's address>/search-api/health
```

These routes only answer this machine and the internal network, skip the per-visitor limit on AI searches, and
show the model and settings, so turn them off afterwards. From Docker on this machine, PxWeb's address is
`host.docker.internal:8080` with Docker Desktop. `MODEL_LABEL` sets the model name each run records.

## On a server

Set these in `.env` and run `./setup.sh`:

| Setting | |
|---|---|
| `PUBLIC_URL` | Where people open PxWeb, such as `https://pxweb.example.dk`. PxWebApi uses it in its links. |
| `WEB_BIND`, `WEB_PORT` | Where your proxy reaches PxWeb: `127.0.0.1` for a proxy on the same machine, otherwise the internal address. |

- **TLS** is your proxy's job. PxWeb, its API and `/reindex` share this one address, served from the root.
- **Visitors' addresses:** PxWebApi rate-limits each visitor, so the proxy must put the visitor's address last in
  `X-Forwarded-For`. A proxy on a public address must be added to `set_real_ip_from` in `pxweb/nginx.conf`.
- **`/reindex`** needs its key. To keep it internal, also block it in the proxy.
- **Everything else** listens on 127.0.0.1 only. Keep it that way: the knowledge base has no login. Run one search-api only.
- **Firewall:** Docker can open published ports past firewalls such as ufw, so restrict access with `WEB_BIND`.

### Backup

Back up `.env` (it has the passwords), `px\`, `catalogue\`, and files you added, such as
`docker-compose.override.yml` or `certs\`. The AI search index can be rebuilt. To restore on a new machine,
unpack the same version, put the files back, empty `KB_API_KEY` and `KB_FOLDER_ID` in `.env` (unless that machine already has
this stack's data in Docker), and run setup.

### Installing a newer version

1. In the old folder: `docker compose stop`.
2. Unpack the new version to a new folder and **copy the old `.env` into it first**: it has the passwords for the
   data Docker keeps. Copy the other backed-up files too, but keep the new version's own `litellm\` and `pxweb\`.
3. Run setup in the new folder, then `setup.cmd reindex`.

## Images

Docker downloads the images from public registries without a login, for linux/amd64 or linux/arm64. Each is
pinned by version and digest in `docker-compose.yml` and `ai-search.yml`, and listed in `VERSION.txt`. The machine
must reach:

| For | Servers |
|---|---|
| Our images, the knowledge base, LiteLLM | `ghcr.io`, `pkg-containers.githubusercontent.com` |
| PostgreSQL and SeaweedFS | `auth.docker.io`, `registry-1.docker.io`, `production.cloudfront.docker.com` |
| OpenAI's models | `api.openai.com` |

If a download fails, setup names the servers it needs. A web proxy for downloads is set up in Docker itself
(Docker Desktop: Settings, Resources, Proxies). Docker Hub limits anonymous downloads per IP address.

### Your own registry

Set `GHCR=registry.example.internal/ghcr` and `DOCKER_HUB=registry.example.internal/docker-hub` in `.env` and run
setup. Image names after those prefixes and the digests must stay the same, so copy each image with all its
platforms using a tool that keeps the digest (`docker pull`/`push` may not), or use a pull-through cache. Images
you build yourself need their lines changed in the compose files. Run `docker login` first if needed.

## Other apps

Only PxWeb has a port. To open the others on this machine, add `docker-compose.override.yml` next to
`docker-compose.yml` with the ones you want, and run setup. If a port is taken, change its first number; keep
`127.0.0.1`.

```yaml
services:
  kb-web:     # the knowledge base's app: http://localhost:3004
    ports: ["127.0.0.1:3004:3004"]
  search-api: # the search API with Swagger UI: http://localhost:5300/swagger
    ports: ["127.0.0.1:5300:5300"]
  pxweb-api:  # PxWebApi alone (also at PxWeb's address, /api/v2): http://localhost:8081/api/v2
    ports: ["127.0.0.1:8081:8080"]
```

## When something goes wrong

`docker compose ps` shows what runs, and `docker compose logs --tail 100 <service>` why something doesn't. The
services are `pxweb-web`, `pxweb-api`, `search-api`, `litellm`, `kb-api`, `kb-web`, `kb-postgres`, `kb-seaweedfs`.

| Symptom | What to do |
|---|---|
| "There are no PX files in px\ yet" | Add PX files, or use [a CNMM database](#a-cnmm-database). |
| Setup stops at "Images" | Allow the servers it names ([Images](#images)). |
| Setup stops at "Starting" | The `start.sh:` lines say why PxWebApi didn't start: no readable PX file, or the database's address, login or a missing table. A database that doesn't answer takes up to 3 minutes to fail. |
| A table opens without numbers | See `pxweb-api`'s log; with CNMM it names the missing table or column. |
| No AI search toggle, or no results | Run setup again. |
| Tables missing or out of date | [Update search](#updating-search) and check that the run `completed`. |
| `429` from PxWeb's API | Too many requests from one address: see "Visitors' addresses" under [On a server](#on-a-server). |
| 401, 404 or 429 in `litellm`'s log | The API key, its model access, or its rate limits. |
| "Embedding failed for N of … segments" | Usually OpenAI's tokens-per-minute limit. Run `setup.cmd reindex` later, or raise the account's tier; search keeps its old index meanwhile. |
| Start over completely | `docker compose down -v`, delete `.env`, run setup. This deletes the AI search index. |

## What has been tested

- PX files and CNMM 2.4 in PostgreSQL, with samples made from Statistics Denmark's 2,307 tables (real metadata,
  made-up numbers), including blue/green swaps. Not with a copy of a real database.
- Setup on macOS (Apple Silicon). Windows and Linux run the same Docker commands, but haven't been tried, nor has
  a real server or your own registry.
- Your own models and rerankers: the connections, with stand-ins, but not search quality or speed. Test that first.

## What is in this folder

| | |
|---|---|
| `setup.cmd`, `setup.sh`, `setup.ps1` | Starts and sets up everything. `setup reindex` restarts PxWebApi and updates search. |
| `docker-compose.yml`, `.env.example` | What runs, and the settings `.env` starts from. |
| `ai-search.yml`, `ai-search.override.yml` | AI search's own compose file, and what this stack changes in it. |
| `px\` | Your PX files. |
| `catalogue\` | `table-metadata.json`, if you add one. |
| `litellm\` | LiteLLM's settings: `openai.yaml`, `gateway.yaml`. |
| `pxweb\` | PxWeb's and its web server's settings, and Danish texts. |
| `setup\` | What setup runs inside a container. |
| `VERSION.txt` | This version, and its images. |

In the repository, two more folders aren't in the zip: [pxwebapi/](pxwebapi/README.md), the PxWebApi image with this
stack's settings, and [dev/](dev/README.md), for running it from source.

## Licences

This folder, search-api, PxWeb 2 and PxWebApi are under the Apache License 2.0 (`LICENSE`, `NOTICE`). The knowledge
base's images are under PineGrove's terms in `LICENSE-knowledge-base.txt`: free to use, also in production, and to
copy into your own registry, but not to change or redistribute. Other images are under their projects' licences.
