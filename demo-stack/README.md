# Demo stack

PxWeb 2 and PxWebApi with AI search, in Docker: a way to show the plugin ([search-api](../src/PxWebAiSearch.Api/README.md))
in a real PxWeb, from this repository.

**It is temporary.** PxWeb's plugin system isn't in upstream yet, so the stack runs PineGrove's forks:
[PineGrove-AI/PxWebApi](https://github.com/PineGrove-AI/PxWebApi) and [PineGrove-AI/PxWeb2](https://github.com/PineGrove-AI/PxWeb2).
They add the plugin system (PxWebApi lists and forwards plugins; PxWeb 2 shows the toggle) and PostgreSQL for
CNMM. Once upstream has merged them, PxWeb's hosting leaves this repository.

## What runs

```
browser, /reindex --> pxweb-web (PxWeb, :8080) --> pxweb-api (PxWebApi) --AI search--> search-api
                                                      |                                 |      |
                      PX files in px/, or your <------+        OpenAI or your <-- litellm    kb-api
                      CNMM database                            own models                      |
                                                                               kb-postgres, kb-seaweedfs
```

| Service | What it does |
|---|---|
| `pxweb-web` | PxWeb 2 (the fork), behind nginx, which also serves `/reindex` at PxWeb's address |
| `pxweb-api` | PxWebApi (the fork) with this stack's config: AI search as a plugin, the tables from PX files or CNMM |
| `search-api` | The plugin |
| `litellm` | The model router: OpenAI, or your own models behind an OpenAI-compatible gateway |
| `kb-api`, `kb-web` | The knowledge base, and its web app to browse what it has read |
| `kb-postgres`, `kb-seaweedfs` | The knowledge base's database and file store |
| `setup` | Not a service: makes the knowledge base's folder and key, indexes the tables, tries a search |

`deploy/docker-compose.yml` has PxWeb and PxWebApi, and includes the rest from the plugin's own
[compose.yml](../compose.yml) at the repo root, with `deploy/.env`. `deploy/ai-search.override.yml` sets what the
stack changes in it: PxWebApi's address, and no port of search-api's own. In the release's zip, the plugin's
file is `ai-search.yml`, next to `docker-compose.yml`, with `litellm/` and `setup/`.

Only PxWeb's port can be opened to other machines. The others stay on 127.0.0.1: the knowledge base has no
sign-in.

## Configuration

Everything is in `deploy/.env`, which setup makes from [deploy/.env.example](deploy/.env.example). The main
choices:

| Setting | |
|---|---|
| `DATA_SOURCE`, `CNMM_*` | PX files in `deploy/px/`, or a CNMM database in PostgreSQL |
| `MODELS`, `OPENAI_*`, `GATEWAY_*` | OpenAI's models, or your own |
| `LANGUAGES` | The tables' languages, the default one first |
| `PUBLIC_URL`, `WEB_BIND`, `WEB_PORT` | Where people open PxWeb |
| `AI_SEARCH_ENABLED` | `false`: PxWeb exactly as without AI search |
| `GHCR`, `DOCKER_HUB` | Your own registry, instead of ghcr.io and Docker Hub |

AI search can also read view counts and descriptions from `deploy/catalogue/table-metadata.json`
([Table metadata](deploy/README.md#table-metadata)).

Setup makes the secrets. After changing `.env`, run setup again: it updates the index if the data or the
languages have changed, and embeds every table again if the embedding model has.

## The folders

- **[deploy/](deploy/README.md)**: the stack people run, zipped by each release as `pxweb-ai-search-<version>.zip`.
  Its README is for whoever runs it: starting it, updating search, PX files and CNMM, languages, models, running
  it on a server, images and troubleshooting.
- **[pxwebapi/](pxwebapi/README.md)**: the `pxweb-ai-search-pxwebapi` image, the fork's PxWebApi with this
  stack's config: the AI search plugin, rate limits, and a start script that builds PxWebApi's index before the
  container is ready.
- **[dev/](dev/README.md)**: running the stack from this checkout, with search-api and PxWebApi built from source,
  stand-ins for the models, a CNMM database to test with, and how releases are made.

## What has been tested

- PX files and CNMM 2.4 in PostgreSQL, with samples made locally from Statistics Denmark's 2,307 tables: their
  titles, variables and values, but made-up numbers. Not with a copy of a real database, and the samples aren't
  in this repository: `dev/cnmm/` has six invented tables to try it with. Blue/green database swaps without
  restarting PxWebApi.
- Setup on macOS (Apple Silicon). Its Windows and Linux server versions run the same Docker commands, but haven't
  been run on those yet.
