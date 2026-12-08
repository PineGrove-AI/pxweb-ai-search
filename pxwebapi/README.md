# PxWebApi

The `pxweb-ai-search-pxwebapi` image: PxWebApi from our fork ([PineGrove-AI/PxWebApi](https://github.com/PineGrove-AI/PxWebApi),
with plugins) and this folder's config. There is no code of ours in it, and no tables: the stack mounts its PX
files, or `start.sh` writes `SqlDb.config` for a CNMM database from the `CNMM_*` settings.

The files first came from the `docker/` folder of [PxTools/PxWebApi](https://github.com/PxTools/PxWebApi) at
commit `11f77ba` (Apache License 2.0).

- **`start.sh`**, the entry point: starts PxWebApi, builds its menu (PX files only) and search index, and only
  then marks the container ready, so services that wait for it get an API with tables.
- **`appsettings.json`**: the `Plugins` section enables AI search. PxWebApi lists it in `/config` and forwards
  `/plugins/ai-search/` to search-api's `/api/pxweb/`, with its label in each language and its `tableSearch`
  capability.
- **`License`** is the licence PxWebApi states for the data in `/config`: CC BY 4.0 here. Change it for yours.
- **Rate limits** (`IpRateLimiting`, outside Development): 100 requests per endpoint per 10 s for each client,
  and 30 AI searches a minute. A rule's path leaves out `/api/v2`, PxWebApi's path base: AI search is
  `get:/plugins/ai-search/search`, though PxWeb calls `/api/v2/plugins/ai-search/search`.
- **The base image** (`PXWEBAPI_IMAGE`) is the fork's release `pinegrove-2.8.0.1`, pinned by digest: plugins, CNMM
  databases in PostgreSQL (with data table columns found however they were created), value codes over 20
  characters, and caching fixes. Our image is built for each release of this repo
  (`.github/workflows/release.yml`).
