# PxWeb with AI search

PxWeb 2 with AI search next to its keyword search: ask in plain language ("Hvor mange kvinder bor i Sengeløse?")
and get the tables that answer it. Everything runs in Docker on Windows, macOS or Linux; only the language models
are outside, at OpenAI or your own. Source: [PineGrove-AI/pxweb-ai-search](https://github.com/PineGrove-AI/pxweb-ai-search).

| You want to | Read |
|---|---|
| See what it is, on your own computer | [Try it on your laptop](#try-it-on-your-laptop) |
| Run it for other people, on a server | [Run it on a server](#run-it-on-a-server) |
| Add AI search to the PxWeb you already run | [Your own PxWeb](#your-own-pxweb) |

The rest of this page is for looking things up: [updating search](#updating-search), [your data](#your-own-px-files),
[languages](#several-languages), [models](#the-models), and [when something goes wrong](#when-something-goes-wrong).

## Try it on your laptop

### What it needs

- **8 GB RAM** and **15 GB free disk**, on x86-64 or ARM64.
- **Docker Desktop** on Windows 10/11 (with WSL 2) or macOS. It needs a paid subscription in larger organisations;
  Rancher Desktop (dockerd engine) is an alternative.
- **An OpenAI API key.** Getting a few thousand tables ready for AI search costs a few cents.
- **Tables:** PX files, in folders for subjects. There are none in the zip. A [CNMM database](#a-cnmm-database)
  works too.
- **Internet access**, to download the images (a few GB the first time) and reach OpenAI.

### Start it

1. Download `pxweb-ai-search-<version>.zip` from the [releases](https://github.com/PineGrove-AI/pxweb-ai-search/releases).
   On Windows, first choose **Unblock** in its Properties if it's there. Unpack it to a short local path, such as
   `C:\pxweb-ai-search`.
2. Put your PX files in `px\`.
3. Start Docker Desktop. Then double-click **`setup.cmd`** on Windows, or run **`./setup.sh`** on macOS.
4. Answer its two questions: where the tables are, and which models (OpenAI, with your key). It checks both.
5. Wait a few minutes while it downloads the images, starts everything, reads the tables for AI search and tries
   one search. Then open <http://localhost:8080> and choose *AI-søgning* in the search mode toggle.

Setup is safe to run again at any time: it only does what isn't done yet. Later, it shows what runs and a menu:
start and check, update search, change the data or the models, stop.

### Change it, stop it, remove it

- **Settings** are in `.env`, which setup makes from `.env.example`; each one is explained there. After changing
  `.env`, run setup again: it updates search if the data or languages changed. To change something before the first
  start, such as the [languages](#several-languages), copy `.env.example` to `.env` and edit it, and setup asks
  nothing.
- **Stop** it with *Stop* in setup's menu, or `docker compose stop` in the folder. Until then, Docker starts it again
  when the computer restarts. Run setup to start it again.
- **Remove** it with `docker compose down -v` in the folder, then delete the folder. This deletes AI search's index,
  which can be made again; your PX files are in `px\`.

## Run it on a server

The same folder and setup as on a laptop, on a Linux server with Docker Engine 25+ and the Compose plugin 2.23.1+.
Run `./setup.sh` as a user who may use Docker. Then:

1. **Your data:** PX files in `px\`, or your [CNMM database](#a-cnmm-database), which setup asks for.
2. **Your models,** if not OpenAI's: [The models](#the-models).
3. **The address,** in `.env`, then run `./setup.sh` again:

   | Setting | |
   |---|---|
   | `PUBLIC_URL` | Where people open PxWeb, such as `https://pxweb.example.dk`. PxWebApi uses it in its links. |
   | `WEB_BIND`, `WEB_PORT` | Where your proxy reaches PxWeb: `127.0.0.1` for a proxy on the same machine, otherwise the internal address. |

4. **A proxy in front,** for TLS. PxWeb, its API and `/reindex` share this one address, served from the root.
   - **Visitors' addresses:** PxWebApi limits how often each visitor may call it, so the proxy must put the
     visitor's address last in `X-Forwarded-For`. A proxy on a public address must be added to `set_real_ip_from`
     in `pxweb/nginx.conf`.
   - **`/reindex`** needs its key. To keep it internal, also block it in the proxy.
   - **Everything else** listens on 127.0.0.1 only. Keep it that way: the knowledge base, where AI search keeps its
     index, has no login.
   - **Firewall:** Docker can open published ports past firewalls such as ufw, so restrict access with `WEB_BIND`.
5. **Keeping search up to date:** whatever changes the data calls `/reindex` afterwards
   ([Updating search](#updating-search)). Nothing does it on a schedule.
6. **Downloads:** the server must reach the image registries ([Images](#images)), and OpenAI if you use it. Behind
   a web proxy, see [Behind a web proxy](#behind-a-web-proxy).

### Backup

Back up `.env` (it has the passwords), `px\`, `catalogue\`, and files you added, such as
`docker-compose.override.yml` or `certs\`. AI search's index can be made again. To restore on a new machine,
unpack the same version, put the files back, empty `KB_API_KEY` and `KB_FOLDER_ID` in `.env` (unless that machine
already has this stack's data in Docker), and run setup.

### Installing a newer version

1. In the old folder: `docker compose stop`.
2. Unpack the new version to a new folder and **copy the old `.env` into it first**: it has the passwords for the
   data Docker keeps. Copy the other backed-up files too, but keep the new version's own `pxweb\`.
3. Run setup in the new folder, then `./setup.sh reindex`.

## Your own PxWeb

AI search is a plugin for PxWebApi, which PxWeb 2 shows as a search mode toggle next to keyword search. **The
official PxWebApi and PxWeb 2 don't have a plugin system yet.** Until they do, AI search only works with PineGrove's
forks of [PxWebApi](https://github.com/PineGrove-AI/PxWebApi) and [PxWeb 2](https://github.com/PineGrove-AI/PxWeb2):
their releases with a plugin system added, which is to be offered to the official projects. So you can't add AI search to a PxWeb you already run without changing its
PxWebApi and PxWeb 2. Today, you can:

- **Run this stack on your data, next to your PxWeb.** Give it your PX files or your CNMM database, and run it as
  [on a server](#run-it-on-a-server). Your own PxWeb goes on as it is.
- **Use the forks in your own hosting.** Run the forks' images instead of the official ones (such as
  `ghcr.io/pinegrove-ai/pxwebapi:pinegrove-2.8.0.1` and `ghcr.io/pinegrove-ai/pxweb2:pinegrove-2.15.0.1`), and the
  AI search plugin on its own next to them, from `pxweb-ai-search-plugin-<version>.zip`:
  [Running the plugin](https://github.com/PineGrove-AI/pxweb-ai-search/blob/main/src/PxWebAiSearch.Api/README.md#running-the-plugin).
  This hasn't been tried yet with a PxWebApi outside this stack.

Once the official PxWebApi and PxWeb 2 have the plugin system, the second way works without the forks.

## Updating search

One call updates both keyword search and AI search, with `REINDEX_KEY` from `.env`:

```bash
curl -X POST -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex   # start a run
curl -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex           # follow it
```

A run is done when it's in `finished` with `state` `completed`. If it fails, search keeps the old index, so check
the state. On a server, use `PUBLIC_URL` with `/reindex`. Tables already read in a language aren't read again:
2,307 tables took about a minute and a half on our test machine.

- **Call it after every data change**: each database swap, each time new PX files are in place. Until the run is
  done, search shows the old tables. A call during a run is queued.
- **`setup.cmd reindex`** (or `./setup.sh reindex`) does the same, but restarts PxWebApi first (PxWeb is down
  meanwhile). Use it by hand, and with PX files after adding a language's first file or removing its last.

AI search also checks for changes every 5 minutes (`INDEX_CHECK_EVERY_MINUTES`), but that only sees tables already in
PxWebApi's search index, so it doesn't replace the call.

## Your own PX files

With `DATA_SOURCE=PX` (the default), the tables are the PX files in `px\`.

1. Put them there, in folders for subjects. A folder's name in PxWeb is the text in its `Alias_da.txt`
   (`Alias_vi.txt` and so on), in UTF-8.
2. [Update search](#updating-search). Don't change files while it runs.

A table's id is the file's `TABLEID` or `MATRIX`. A file that can't be read is named in `pxweb-api`'s log and left out.

## A CNMM database

CNMM is the database layout statistics offices keep PxWeb's tables in. This stack reads CNMM 2.4 in PostgreSQL.
Choose it in setup (first start, or *Change the data* in the menu), which checks the connection. Or set
`DATA_SOURCE=CNMM` and the `CNMM_*` settings in `.env` and run setup. `CNMM_OPTIONS` takes anything else, such as
`SSL Mode=Require`.

- **The address as Docker reaches it**: `host.docker.internal` for a database on the same machine with Docker
  Desktop, otherwise its name or IP. `localhost` is the container itself.
- **A login** that can read the CNMM and data tables and make temporary tables (`TEMPORARY`). A read-only replica
  doesn't work.
- `DatabaseName` in `DataStorage` is the data tables' schema, in the same database.

### Swapping to a new database

`CNMM_HOST` can be an address you move to a new database, so the old one serves until the new one is ready.
PxWebApi needs no restart:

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

## Several languages

List the languages in `.env`, the default first, and run setup: `LANGUAGES=da:Dansk,vi:Tiếng Việt`.

- **PX files:** one file per language with the same table id, or one file with several languages.
- **CNMM:** the first language is the database's main one. For the others, give their table name endings:
  `CNMM_LANGUAGE_SUFFIXES=vi:VI` for tables such as `MAINTABLE_VI` (several separated by commas).

A language without tables is left out. Each language has its own AI search index, so a Vietnamese page only finds
Vietnamese tables. AI search works in any language but is only tuned for Danish.

## The models

AI search uses a chat model, which turns the question into a search, and an embedding model, which turns tables
and questions into numbers that can be compared by meaning. A reranker, if your models have one, puts the best
tables first. Choose OpenAI's or your own in setup (*Change the models* in its menu), or set `MODELS_*` in `.env`
and run setup: `.env.example` explains each one.

- **OpenAI** (the default): your API key, `gpt-4.1-mini` and `text-embedding-3-large` (or `-small`), asked for
  1,024 numbers. OpenAI has no reranker (`MODELS_RERANK=none`).
- **Your own models**, behind an OpenAI-compatible API such as vLLM or a LiteLLM gateway: its address without
  `/v1` (not `localhost`: it's called from a container), its key, and its names for the chat model, the embedding
  model and the reranker (`none` if it has none). The embedding model must give 1,024 numbers, as bge-m3 does.

**Changing the embedding model** reads every table again, which setup does when the address, the model or
`MODELS_EMBEDDING_DIMENSIONS` changes; run `setup.cmd reindex --fresh` if your API swaps the model under the same
name. When OpenAI turns calls away for a moment (its tokens-per-minute limit), the knowledge base waits and tries
again.

### Behind a web proxy

search-api and the knowledge base call the models, and setup checks them. If setup can't reach the models when it
checks the key, or stops at "AI search index" with connection or certificate errors in `docker compose logs kb-api`,
create `docker-compose.override.yml` next to `docker-compose.yml` with what applies, and run setup:

```yaml
x-proxy: &proxy
  HTTPS_PROXY: http://proxy.example.local:8080   # a proxy to reach api.openai.com
  NO_PROXY: localhost,127.0.0.1,search-api,kb-api,pxweb-api
  SSL_CERT_FILE: /certs/proxy-root-ca.pem        # a proxy that inspects TLS: its root certificate in certs\

services:
  search-api:
    environment: *proxy
    volumes: ["./certs:/certs:ro"]
  kb-api:
    environment: *proxy
    volumes: ["./certs:/certs:ro"]
  setup:
    environment: *proxy
    volumes: ["./certs:/certs:ro"]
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

## Other apps

Only PxWeb has a port. To open the others on this machine, add `docker-compose.override.yml` next to
`docker-compose.yml` with the ones you want, and run setup. If a port is taken, change its first number; keep
`127.0.0.1`.

```yaml
services:
  kb-web:     # the knowledge base's app, to browse what AI search has read: http://localhost:3004
    ports: ["127.0.0.1:3004:3004"]
  search-api: # the search API with Swagger UI: http://localhost:5300/swagger
    ports: ["127.0.0.1:5300:5300"]
  pxweb-api:  # PxWebApi alone (also at PxWeb's address, /api/v2): http://localhost:8081/api/v2
    ports: ["127.0.0.1:8081:8080"]
```

## Images

Docker downloads the images from public registries without a login, for linux/amd64 or linux/arm64. Each is
pinned by version and digest in `docker-compose.yml` and `ai-search.yml`, and listed in `VERSION.txt`. The machine
must reach:

| For | Servers |
|---|---|
| Our images and the knowledge base | `ghcr.io`, `pkg-containers.githubusercontent.com` |
| PostgreSQL, SeaweedFS and Python (for setup) | `auth.docker.io`, `registry-1.docker.io`, `production.cloudfront.docker.com` |
| OpenAI's models | `api.openai.com` |

If a download fails, setup names the servers it needs. A web proxy for downloads is set up in Docker itself
(Docker Desktop: Settings, Resources, Proxies). Docker Hub limits anonymous downloads per IP address.

### Your own registry

Set `GHCR=registry.example.internal/ghcr` and `DOCKER_HUB=registry.example.internal/docker-hub` in `.env` and run
setup. Image names after those prefixes and the digests must stay the same, so copy each image with all its
platforms using a tool that keeps the digest (`docker pull`/`push` may not), or use a pull-through cache. Images
you build yourself need their lines changed in the compose files. Run `docker login` first if needed.

## When something goes wrong

`docker compose ps` shows what runs, and `docker compose logs --tail 100 <service>` why something doesn't. The
services are `pxweb-web`, `pxweb-api`, `search-api`, `kb-api`, `kb-web`, `kb-postgres`, `kb-seaweedfs`.

| Symptom | What to do |
|---|---|
| "There are no PX files in px\ yet" | Add PX files, or use [a CNMM database](#a-cnmm-database). |
| Setup stops at "Images" | Allow the servers it names ([Images](#images)). |
| Setup stops at "Starting" | The `start.sh:` lines say why PxWebApi didn't start: no readable PX file, or the database's address, login or a missing table. A database that doesn't answer takes up to 3 minutes to fail. |
| A table opens without numbers | See `pxweb-api`'s log; with CNMM it names the missing table or column. |
| No AI search toggle, or no results | Run setup again. |
| Tables missing or out of date | [Update search](#updating-search) and check that the run `completed`. |
| `429` from PxWeb's API | Too many requests from one address: see "Visitors' addresses" under [Run it on a server](#run-it-on-a-server). |
| 401, 404 or 429 from the models in `kb-api`'s or `search-api`'s log | The API key, its access to the models, or its rate limits. |
| "Embedding failed for N of … segments" | Usually OpenAI's tokens-per-minute limit, for longer than the knowledge base waits. Run `setup.cmd reindex` later, or raise the account's tier; search keeps its old index meanwhile. |
| Start over completely | `docker compose down -v`, delete `.env`, run setup. This deletes the AI search index. |

## What has been tested

- PX files and CNMM 2.4 in PostgreSQL, with samples made from Statistics Denmark's 2,307 tables (real metadata,
  made-up numbers), including database swaps. Not with a copy of a real database.
- Setup on macOS (Apple Silicon). Windows and Linux run the same Docker commands, but haven't been tried, nor has
  a real server or your own registry.
- Your own models and rerankers: the connections, with stand-ins, but not search quality or speed. Test that first.
- A web proxy, or a proxy that inspects TLS: not tried.

## What is in this folder

| | |
|---|---|
| `setup.cmd`, `setup.sh`, `setup.ps1` | Starts and sets up everything. `setup reindex` restarts PxWebApi and updates search. |
| `docker-compose.yml`, `.env.example` | What runs, and the settings `.env` starts from. |
| `ai-search.yml`, `ai-search.override.yml` | AI search's own compose file, and what this stack changes in it. |
| `px\` | Your PX files. |
| `catalogue\` | `table-metadata.json`, if you add one. |
| `pxweb\` | PxWeb's and its web server's settings, and Danish texts. |
| `setup\` | What setup runs inside a container. |
| `VERSION.txt` | This version, and its images. |

The repository has two more folders, not in the zip:
[pxwebapi/](https://github.com/PineGrove-AI/pxweb-ai-search/tree/main/demo-stack/pxwebapi), the PxWebApi image with
this stack's settings, and [dev/](https://github.com/PineGrove-AI/pxweb-ai-search/tree/main/demo-stack/dev), for
running it from source.

## Licences

This folder, search-api, PxWeb 2 and PxWebApi are under the Apache License 2.0 (`LICENSE`, `NOTICE`). The knowledge
base's images are under PineGrove's terms in `LICENSE-knowledge-base.txt`: free to use, also in production, and to
copy into your own registry, but not to change or redistribute. Other images are under their projects' licences.
