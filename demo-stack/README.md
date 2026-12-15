# Demo stack

PxWeb 2 and PxWebApi with the AI search plugin, in Docker: the plugin shown in a real PxWeb. It runs PineGrove's
forks until upstream PxWeb has the plugin system ([why](../README.md#moving-parts)).

## What runs

```
browser, /reindex --> pxweb-web (PxWeb, :8080) --> pxweb-api (PxWebApi) --AI search--> search-api
                                                      |                                 |      |
                      PX files in px/, or a  <--------+        OpenAI or your <-- litellm    kb-api
                      CNMM database                            own models                      |
                                                                               kb-postgres, kb-seaweedfs
```

| Service | |
|---|---|
| `pxweb-web` | PxWeb 2 (the fork) behind nginx, which also serves `/reindex` |
| `pxweb-api` | PxWebApi (the fork) with AI search as a plugin ([pxwebapi/](pxwebapi/README.md)) |
| `search-api`, `litellm`, `kb-*` | The plugin and what it needs, from the plugin's [compose.yml](../compose.yml) |
| `setup` | Not a service: sets up the knowledge base, indexes, tries a search |

`deploy/docker-compose.yml` has PxWeb and PxWebApi and includes the plugin's `compose.yml` from the repo root;
`deploy/ai-search.override.yml` gives it PxWebApi's address and takes away search-api's own port. In the release
zip, the plugin's file sits next to it as `ai-search.yml`. Only PxWeb's port can be opened to other machines.

## The folders

| | For |
|---|---|
| [deploy/](deploy/README.md) | Whoever runs it: the stack, zipped by each release. Its README covers setup, data, models, servers and troubleshooting. |
| [pxwebapi/](pxwebapi/README.md) | The PxWebApi image: the fork with this stack's config. |
| [dev/](dev/README.md) | Developers: running it from source, stand-ins for the models, a CNMM test database, releases. |
