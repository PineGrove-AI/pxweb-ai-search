# PxWeb with AI search

PxWeb 2 with an AI search next to its keyword search: ask a question in plain language ("Hvor mange kvinder bor i
Sengeløse?") and get the tables that answer it. Everything runs in Docker, on a Windows PC, a Mac or a Linux
server. Only the language models are outside it: at OpenAI, or your own.

This folder is the ready-made stack from [PineGrove-AI/pxweb-ai-search](https://github.com/PineGrove-AI/pxweb-ai-search).
PxWeb 2 and PxWebApi come from PineGrove's forks for now, which add the plugin system AI search uses.

| You can choose | With | |
|---|---|---|
| The data: PX files, or a CNMM database in PostgreSQL | `DATA_SOURCE` | [Your own PX files](#your-own-px-files), [A CNMM database](#a-cnmm-database) |
| The languages | `LANGUAGES` | [Several languages](#several-languages) |
| The models: OpenAI's, or your own | `MODELS` | [The models](#the-models) |
| Where the images come from | `GHCR`, `DOCKER_HUB` | [Images](#images) |

After new data, **something has to call `/reindex`**: see [Updating search](#updating-search). Nothing here does it
on a schedule.

**Bring your own tables.** There is no data in this folder: put your PX files in `px\`, or point it at your CNMM
database. Setup says so if there is neither.

## What it needs

- **8 GB RAM** or more and **15 GB free disk**, on x86-64 or ARM64. A large CNMM database of your own needs its own
  space.
- **Windows 10 or 11** with virtualization on (WSL 2) and **Docker Desktop**
  (<https://docs.docker.com/desktop/setup/install/windows-install/>). Docker Desktop needs a paid subscription
  in larger organisations; Rancher Desktop (<https://rancherdesktop.io>, with the "dockerd (moby)"
  engine) is an alternative.
- Or **macOS** with **Docker Desktop** (<https://docs.docker.com/desktop/setup/install/mac-install/>).
- Or **Linux** with **Docker Engine 25** or newer and the **Compose plugin 2.23.1** or newer.
- **Access to the servers the images come from**: see [Images](#images). Docker downloads a few GB the first time.
- **An OpenAI API key**, with access to the models in `.env.example`, **or your own models** behind an
  OpenAI-compatible gateway.

## Start it

Unpack the zip to a short path on the machine's own disk, such as `C:\pxweb-ai-search`. On Windows, first open the
zip's Properties and choose **Unblock**, if it's there: Windows may block scripts from a downloaded zip.

| Windows | macOS | Linux |
|---|---|---|
| Start Docker Desktop, then double-click **`setup.cmd`** | Start Docker Desktop, then **`./setup.sh`** in Terminal | **`./setup.sh`**, as a user who may use Docker |

`setup.cmd` on Windows is `./setup.sh` on macOS and Linux, also with the commands below, such as `setup.cmd reindex`.

Before the first start, put your PX files in `px\` ([Your own PX files](#your-own-px-files)), or have your CNMM
database's address and login at hand ([A CNMM database](#a-cnmm-database)).

**The first start asks two things**, and checks each answer before it goes on:

1. Where the tables are: PX files in `px\`, or a CNMM database. For a database it asks for the server, port,
   database, schema, login and password, connects as PxWeb will, and says what is missing, if anything.
2. Which models: OpenAI, with your API key, or your own behind an OpenAI-compatible gateway. It checks that the
   key works.

Everything else has a default in `.env`, which setup makes from `.env.example`. To change something before the
first start, such as the languages, copy `.env.example` to `.env` and change it there: setup then asks nothing.

Then Docker downloads the images, PxWebApi indexes the tables, and the knowledge base embeds them all (a few cents
at OpenAI per few thousand tables). After the download, that takes a few minutes. It ends with a test search and
PxWeb's address, <http://localhost:8080>: choose *AI-søgning* in the search mode toggle. Only this machine can open
it. On a server, see [On a server](#on-a-server).

**Later starts show what runs**, with the data, the models and the AI search index, **and a menu**: start and
check everything, update search now, change the data, change the models, or stop. Press
Enter to start and check everything, which is also what to do **after changing `.env`**. Setup only does what is
needed: if the data source, its address or the languages have changed, it updates the index, and if the
embedding model has, it embeds every table again.

Docker starts everything again after a restart. Without a terminal, such as from another program, setup asks
nothing and shows no menu: it starts and checks everything.

## Updating search

Keyword search and AI search have indexes of their own. One call updates both, for PX files and for CNMM, with
the value of `REINDEX_KEY` from `.env`:

```bash
curl -X POST -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex
curl -H "X-Reindex-Key: <REINDEX_KEY>" http://localhost:8080/reindex
```

The first starts a run and answers at once with its `id`. The second shows how far it is: a run is done when it
is in `finished`, with the `state` `completed` or `failed`. On a server, use `PUBLIC_URL` with `/reindex`.

- **Your system calls it after every change**: each database swap, and each time new PX files are in place. Until
  a run is done, search shows the old tables.
- If the data changes again during a run, call it again. The call is queued, and runs after the current one.
- AI search uses its old index until the new one is ready, also if the run fails. So check that the run's
  `state` is `completed`.
- Everything is read again, but a language whose tables are unchanged isn't embedded again. With 2,307 tables from
  CNMM, a run took about a minute and a half on our test machine, with stand-in models.
- It doesn't restart PxWebApi. `setup.cmd reindex` does the same as the call, but restarts PxWebApi first, so PxWeb is
  unavailable meanwhile. Use it by hand, and with PX files after adding a language's first file or removing
  its last one.

AI search also looks for changes itself every 5 minutes (`INDEX_CHECK_EVERY_MINUTES`). That doesn't replace the
call: it only sees tables that are already in PxWebApi's search index, which isn't rebuilt by itself.

## Your own PX files

With `DATA_SOURCE=PX`, PxWeb and AI search use the PX files in `px\`.

1. Put them there, in any folders you like, and take out the ones you don't want. Folders become PxWeb's
   subjects. A folder's name in PxWeb is the text in its `Alias_da.txt` (`Alias_vi.txt` and so on), in UTF-8.
2. Run **`setup.cmd reindex`**, or call `/reindex`. Don't change files while it runs.

A file that can't be read is named in PxWebApi's log and left out; the rest still work. A table's id is the
`TABLEID` or `MATRIX` in the file, not the file's name.

AI search can know more about the tables than PxWebApi does, from `catalogue\table-metadata.json`: how often
each table is viewed, which search favours, and a description written for search to find it by, in each language:

```json
{ "FOLK1A": { "views": 45728, "semantic_description": { "da": "Hvor mange der bor i hver kommune ...", "en": "..." } } }
```

Any table may have any of them, and the rest none. It works for CNMM too, and without the file. Update search after
changing it: AI search doesn't notice the file change by itself. A description that PxWebApi gives (a PX file's
`DESCRIPTION`, or CNMM's `MenuSelection.Description`) is used too, unless it is only the title again.
`table-views.csv` from earlier versions is no longer read: put its view counts in `table-metadata.json`.

## A CNMM database

Set `DATA_SOURCE=CNMM` in `.env` and run setup. PxWebApi then reads a CNMM database in PostgreSQL, and AI search
gets its tables from PxWebApi, as with PX files. Only CNMM 2.4 has been tested, and only with samples made from a
real catalogue, not with a copy of a real database.

Setup asks for the database on the first start, or later under *Change the data* in its menu, and checks the
connection. Or set `CNMM_HOST`, `CNMM_PORT`, `CNMM_DATABASE`, `CNMM_SCHEMA`, `CNMM_USER`, `CNMM_PASSWORD` and
`CNMM_VERSION` in `.env` yourself, and run setup. `CNMM_OPTIONS` has anything else, such as `SSL Mode=Require`.

What PxWeb needs from the database:

- **Its address as Docker reaches it.** For a database on the same machine, that's `host.docker.internal` with
  Docker Desktop, otherwise the machine's name or IP address: `localhost` is the container itself.
- **A login** that can read the CNMM tables and the data tables, and make temporary tables (PostgreSQL's
  `TEMPORARY` privilege). A read-only replica doesn't work.
- `DatabaseName` in `DataStorage` is the data tables' schema, in the same database.

### Swapping it (blue/green)

`CNMM_HOST` can be an address that leads to another database after a swap. PxWebApi needs no restart:

1. Make the new database ready, then move the address to it.
2. **Call `/reindex`** (see [Updating search](#updating-search)), after **every** swap.
3. Keep the old database running for at least 10 seconds, so that requests in progress can finish.

PxWebApi only uses each connection for 5 seconds (`CNMM_CONNECTION_SECONDS`), so it has left the old database soon
after. Without that it would go on reading the old one for as long as its connections were open.
`/reindex` waits 10 seconds before it starts (`INDEX_SETTLE_SECONDS`, which must be longer), then empties
PxWebApi's cache. If the address is a DNS name, the new address must also have reached this machine by then: use
a low TTL, or raise `INDEX_SETTLE_SECONDS`. Until the run is done, search shows the old tables, some answers may
still come from the cache, and a table that is gone gives an error. The old and new database need
the same schema name, users and passwords.

## Several languages

List the tables' languages in `.env`, the default one first, and run setup:

```
LANGUAGES=da:Dansk,vi:Tiếng Việt
```

- **PX files:** use one file per language with the same table id, or one file with several languages (`LANGUAGES` in the
  file). A language without any files is left out until it has some.
- **CNMM:** the first language is the database's main one. Give the others' table name endings: with tables
  such as `MAINTABLE_VI`, set `CNMM_LANGUAGE_SUFFIXES=vi:VI`. Several languages can be separated by commas. A
  language without an ending is left out. If the tables with an ending aren't there, PxWebApi can't start, and
  setup shows which table is missing.

Each language has its own AI search index. On a Vietnamese page, people only find tables that are available in
Vietnamese. PxWeb's own texts are in Danish, English, Norwegian, Swedish and Arabic, and in English for other
languages. AI search works in any language, but has only been tuned for Danish.

## The models

All calls go through the stack's own LiteLLM. Setup's menu has *Change the models*, which checks the key. After
changing anything here by hand, run setup.

- **`MODELS=openai`** (the default) uses `OPENAI_API_KEY`, `OPENAI_CHAT_MODEL` and `OPENAI_EMBEDDING_MODEL`
  (`text-embedding-3-large` or `-small`). `OPENAI_BASE_URL` is for another service that works like OpenAI's. LiteLLM's
  settings are in `litellm/openai.yaml`.
- **`MODELS=gateway`** uses your own models, through an OpenAI-compatible gateway such as LiteLLM: set
  `GATEWAY_URL` (ending in `/v1`) and `GATEWAY_API_KEY`. The model names are `chat`, `embedding` and `rerank` unless
  changed with `GATEWAY_*_MODEL`. The embedding model must give 1,024
  numbers (bge-m3 does). Qwen is told not to think first. LiteLLM's settings are in `litellm/gateway.yaml`.

`GATEWAY_URL` is used from inside a container: for a gateway on the same machine, use the machine's name or
IP address, not `localhost`.

**Changing the embedding model** means embedding every table again, since a question can only be compared
with tables embedded by the same model. Setup does it when `.env` has another model, address or `MODELS`. Run
`setup.cmd reindex --fresh` yourself if the gateway gets another embedding model under the same name. AI search's
results are wrong until it's done.

**Reranking:** a *reranker* reads each candidate table against the question and orders them. OpenAI has none, so
with `MODELS=openai` the knowledge base keeps its own order, and its log has a warning for every search: `KB rerank
failed; falling back to retrieval order`. That is expected. With `MODELS=gateway`, up to 200 candidates are
reranked for each search. We have tested the connections to such models with stand-ins, but not how
good or fast the search is with them: test that before you rely on it.

### Behind a web proxy

With OpenAI, only LiteLLM talks to the internet. Signs that it needs a web proxy, or that the network inspects TLS
(and signs with its own root certificate): setup stops at "AI search index", and `docker compose logs litellm`
shows connection or `CERTIFICATE_VERIFY_FAILED` errors. Then make `docker-compose.override.yml` next to
`docker-compose.yml`, which Docker reads by itself, with what applies, and run setup:

```yaml
services:
  litellm:
    environment:
      # The proxy, if it needs one to reach api.openai.com.
      HTTPS_PROXY: http://proxy.example.local:8080
      NO_PROXY: localhost,127.0.0.1
      # A proxy that inspects TLS: its root certificate, as a PEM file in certs\.
      SSL_CERT_FILE: /certs/proxy-root-ca.pem
      REQUESTS_CA_BUNDLE: /certs/proxy-root-ca.pem
    volumes:
      - ./certs:/certs:ro
```

## Testing search quality

The [Langfuse search eval harness](https://github.com/PineGrove-AI/langfuse-search-eval-harness) asks AI search a set
of questions with known answers, and records each run in Langfuse with the search version, prompt and settings, so runs
can be compared. It is an add-on with a setup of its own, and Langfuse isn't included. It calls the search API through
PxWeb's address, once `SEARCH_TEST_ROUTES=true` is in `.env` and setup has run (it is off by default):

```
SEARCH_API_URL=http://<PxWeb's address>/search-api/search
SEARCH_API_HEALTH_URL=http://<PxWeb's address>/search-api/health
```

Even then, only this machine and the internal network can use them (10.x, 172.16-31.x, 192.168.x): they skip PxWebApi's
limit on AI searches per visitor, and `/health` shows the model and settings. Turn it off again when the tests are done. From a harness in Docker on this machine,
PxWeb's address is `host.docker.internal:8080` with Docker Desktop. With Docker Engine on Linux, use the server's internal
address, with `WEB_BIND` set to it.

`MODEL_LABEL` in `.env` sets the model name the search API reports, which the harness records with each run.

## On a server

In `.env`, then run `./setup.sh`:

| Setting | |
|---|---|
| `PUBLIC_URL` | Where people open PxWeb, such as `https://pxweb.example.dk`. PxWebApi uses it in its links. |
| `WEB_BIND`, `WEB_PORT` | Where your proxy reaches PxWeb. `127.0.0.1` for a proxy on the same machine, otherwise the server's internal address. |

- **TLS:** your own proxy handles it and sends everything to `WEB_PORT`. PxWeb, its API and `/reindex` all have
  this one address. PxWeb is served from the root, not a subfolder.
- **Visitors' addresses:** PxWebApi limits how many requests each visitor can make, so your proxy must send the
  visitor's address last in `X-Forwarded-For`. Its own address must be a private one (10.x, 172.16-31.x or
  192.168.x); otherwise add it to `set_real_ip_from` in `pxweb/nginx.conf`. If not, all visitors share one limit.
- **`/reindex`** needs its key. If only internal systems should reach it, block it in your proxy too, and let them
  call it directly on `WEB_PORT`. PxWebApi's admin API isn't available there at all.
- **Everything else** listens on 127.0.0.1 only. Keep it that way: the knowledge base has no login. Only one
  search-api may run.
- **Firewall:** Docker opens published ports past some Linux firewalls (such as ufw), so restrict access by
  choosing `WEB_BIND`.

This setup hasn't been tested on a real Linux server yet, only its commands and containers on a Mac.

### Backup

Back up `.env` (it has the passwords), `px/`, `catalogue/`, the files you changed or added (such as
`docker-compose.override.yml` or `certs/`). The AI search index doesn't need a backup,
because it can be made again.

To restore it on a new machine:

1. Unpack this version, and put the saved files back in it.
2. In `.env`, empty `KB_API_KEY` and `KB_FOLDER_ID`, and run setup. It makes a new knowledge base and index.
   If the new machine already has data from this stack in Docker, don't empty them.

## Images

There are no images in this folder. Docker downloads them from public registries, without a login, for linux/amd64
or linux/arm64 (such as Apple Silicon). `docker-compose.yml` and `ai-search.yml` name each one with its version and
digest, so it is always exactly the same image. They are also listed in `VERSION.txt`. The machine must be able to reach:

| For | Servers |
|---|---|
| Our images, the knowledge base and LiteLLM | `ghcr.io`, `pkg-containers.githubusercontent.com` |
| PostgreSQL (pgvector) and SeaweedFS | `auth.docker.io`, `registry-1.docker.io`, `production.cloudfront.docker.com` |
| The models, with OpenAI | `api.openai.com` |

The servers the files come from can change. If a download fails, setup says which servers it needs: allow them, and
run it again. Docker downloads the images itself, so a web proxy, or a network that inspects TLS, must be set up in
Docker too (in Docker Desktop: Settings, Resources, Proxies). [Behind a web proxy](#behind-a-web-proxy) is only for
the calls to the models. Docker Hub also limits downloads without a login for each IP address, which a whole office may share.

### Your own registry

To download the images from your own registry instead, set these in `.env`, and run setup:

```
GHCR=registry.example.internal/ghcr
DOCKER_HUB=registry.example.internal/docker-hub
```

- The image names after those addresses, and the digests, must be the same. `ghcr.io/berriai/litellm` is then
  `registry.example.internal/ghcr/berriai/litellm`.
- **Copy each image with all its platforms.** The digest is for all of them together, so a copy of only
  linux/amd64 has another digest, and can't be downloaded. `docker pull`, `tag` and `push` may change it too: use a
  tool that copies the whole image. A registry that fetches images from the public ones (a pull-through cache)
  normally keeps the digest.
- Images you build yourself have other digests: change their lines in `docker-compose.yml` or `ai-search.yml`.
- If the registry needs a login, run `docker login` before setup.

This hasn't been tested with a real registry.

### Installing a newer version

1. In the old folder: `docker compose stop`.
2. Unpack the new version into a new folder, and **copy the old `.env` into it before anything else**. It has the
   passwords for the data Docker keeps. Copy the other files under [Backup](#backup) too, but keep the new
   version's own `litellm/`, `pxweb/` and other files.
3. Run setup in the new folder, then `setup.cmd reindex`.

## Other apps

Only PxWeb has a port of its own, so nothing else on the machine can be in the way. The others can be opened on this
machine too, in `docker-compose.override.yml` next to `docker-compose.yml`. Leave out the ones you don't need, and
run setup. With one already (such as for a proxy), add the services to it.

```yaml
services:
  kb-web:     # the knowledge base's app, with the tables it has read: http://localhost:3004
    ports: ["127.0.0.1:3004:3004"]
  search-api: # the search API, with Swagger UI: http://localhost:5300/swagger
    ports: ["127.0.0.1:5300:5300"]
  pxweb-api:  # PxWebApi on its own (PxWeb's address has it at /api/v2 too): http://localhost:8081/api/v2
    ports: ["127.0.0.1:8081:8080"]
```

If a port is taken, change its first number. Keep `127.0.0.1`: the knowledge base has no sign-in.

## When something goes wrong

```bash
docker compose ps
docker compose logs --tail 100 <service>
```

The services are `pxweb-web`, `pxweb-api`, `search-api`, `litellm`, `kb-api`, `kb-web`, `kb-postgres` and `kb-seaweedfs`.

- **"There are no PX files in px\ yet"**: setup has no tables to show. Put your PX files in `px\`, or set up
  [a CNMM database](#a-cnmm-database).
- **Setup stops at "Images"**: Docker couldn't download one. Setup names the servers it needs: see [Images](#images).
- **Setup stops at "Starting"**: the lines from `start.sh:` say why PxWebApi couldn't start. With PX files,
  at least one must be readable. With CNMM, it may be the address, the login or a missing table. It can
  take 3 minutes to find out that a database doesn't answer. Setup stops PxWebApi after that: fix the problem, and
  run setup again.
- **A table opens without numbers, or with an error**: look in `pxweb-api`'s log. With CNMM, it names the table or
  column it couldn't find.
- **No AI search toggle, or a search finds nothing**: run setup again, which finishes whatever the first
  start didn't.
- **Tables are missing or out of date**: call `/reindex`, and check that its `state` is `completed`.
- **`429` from PxWeb's API**: too many requests from one address. See "Visitors' addresses" above.
- **401, 404 or 429 in `litellm`'s log**: the key, its access to the models, or its rate limits.
- **"Embedding failed for N of … segments"**: usually OpenAI's tokens-per-minute limit (2,307 tables are about
  550,000 tokens). Refused requests are retried, and the tables are tried up to three times. If it still fails,
  run `setup.cmd reindex` later, or raise the account's usage tier. AI search keeps its old index.
- **Start over completely**: this deletes the knowledge base and its index. Run `docker compose down -v`, delete
  `.env` and run setup.

## What is in this folder

| | |
|---|---|
| `setup` | Starts everything and sets it up. `setup reindex` restarts PxWebApi and updates search. |
| `docker-compose.yml`, `.env.example` | What runs, and the settings `.env` starts from. |
| `ai-search.yml`, `ai-search.override.yml` | AI search: the plugin's own compose file, which `docker-compose.yml` includes, and what this stack changes in it. |
| `px/` | Your PX files. Only `README.txt` is there at first. |
| `litellm/` | The models: `openai.yaml` and `gateway.yaml`. |
| `pxweb/` | PxWeb's and its web server's settings, and Danish texts. |
| `catalogue/` | `table-metadata.json`, if you add it: how often each table is viewed, and descriptions for search. |
| `setup/setup.py` | What setup does in the knowledge base and search API (in a container). |
| `VERSION.txt` | Which version this is, and its images. |
| `LICENSE`, `NOTICE`, `LICENSE-knowledge-base.txt` | The licences (below). |

## Licences

This folder, search-api and PxWeb's configuration are under the Apache License 2.0 (`LICENSE` and `NOTICE`), and so
are PxWeb 2 and PxWebApi. The knowledge base's images come under PineGrove's own terms, in
`LICENSE-knowledge-base.txt`: free to use, also in production, and to copy into your own registry, but not to change
or redistribute. The other images, such as LiteLLM, PostgreSQL and SeaweedFS, are under their projects' licences.
