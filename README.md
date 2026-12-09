# PxWeb AI Search

AI search for [PxWeb 2](https://github.com/PxTools/PxWeb2): people ask a question in plain language, such as "Hvor
mange kvinder bor i Sengeløse?", and get the tables that answer it. It sits next to PxWeb's keyword search, as a
plugin for PxWebApi, and works with PX files and CNMM databases.

- **To run it**, download `pxweb-ai-search-<version>.zip` from the [releases](https://github.com/PineGrove-AI/pxweb-ai-search/releases),
  unpack it and run `setup.cmd` (Windows) or `./setup.sh` (macOS, Linux). Everything runs in Docker; the folder's
  [README](deploy/README.md) has the rest.
- **To work on it**, see [dev/README.md](dev/README.md).

## How it works

```
PxWeb (browser) --GET /config---------------------------------> PxWebApi: lists the ai-search plugin
PxWeb (browser) --GET /plugins/ai-search/search?query=..------> PxWebApi --> search-api GET /api/pxweb/search
```

PxWeb's browser only talks to PxWebApi. PxWebApi lists AI search in `/config` and forwards
`/plugins/ai-search/` to **search-api**, this repo's .NET service. PxWeb 2 then shows a search mode toggle:
keyword search, or AI search. Keyword search is the fallback if AI search fails.

A search:

1. **Intent.** One call to a chat model turns the question into `{ query, keywords, breakdowns, frequency }`, as
   JSON. The prompt is the language's (`src/PxWebAiSearch.Api/Prompts/`).
2. **Retrieval.** The query and keywords go to the knowledge base, which searches one record per table (title,
   subjects, a digest of the values) with vectors and keywords, and reranks if it has a reranker.
3. **Tables.** The table codes are read from the results in order. Tables whose period can't cover a year the
   question names ("i 2025") move down.

**Indexing:** search-api knows the tables only from PxWebApi's public API (`GET /tables` and each table's
metadata, in every language PxWebApi serves), so it works the same with PX files and any CNMM database
PxWebApi reads. `POST /api/reindex` brings both PxWebApi's keyword index and AI search up to date after new
data: it reads every table, builds each language's catalogue, and switches search to it once it is ready. If
anything fails, search goes on with the old one. Without a call, search-api checks PxWebApi's table list every
5 minutes. There is no schedule: whatever changes the data calls `/reindex`, which the stack in `deploy/` serves at
PxWeb's address.

**Languages:** each language PxWebApi serves gets its own catalogue, and a search reads the page's language
only. Danish has its own prompt, tuned on 79 questions against Statistics Denmark's 2,307 tables. Other
languages share a general prompt; add `search-intent.<language>.md` for another.

## What it depends on

- **PxWebApi and PxWeb 2 from PineGrove's forks, for now:** [PineGrove-AI/PxWebApi](https://github.com/PineGrove-AI/PxWebApi)
  and [PineGrove-AI/PxWeb2](https://github.com/PineGrove-AI/PxWeb2). They add the plugin system (PxWebApi lists
  and forwards plugins; PxWeb 2 shows the toggle) and PostgreSQL for CNMM. Each change is offered upstream on a
  branch of its own; once they are merged, this repo works with upstream's images.
- **PineGrove's knowledge base**, which does the retrieval. It comes as images under its own terms
  ([deploy/LICENSE-knowledge-base.txt](deploy/LICENSE-knowledge-base.txt)): free to use, also in production, but
  not open source.
- **Language models** behind an OpenAI-compatible API, through LiteLLM: OpenAI's by default, or your own.

## What has been tested

- PX files and CNMM 2.4 in PostgreSQL, with samples made locally from Statistics Denmark's 2,307 tables: their
  titles, variables and values, but made-up numbers. Not with a copy of a real database, and the samples aren't
  in this repository: `dev/cnmm/` has six invented tables to try it with. Blue/green database swaps without
  restarting PxWebApi.
- With OpenAI's models and no reranker, the right table was in the top 3 for 71–78% of the 79 Danish questions,
  depending on the run. With self-hosted models and a reranker on a GPU, 92–94%.
- Setup on macOS (Apple Silicon). Its Windows and Linux server versions run the same Docker commands, but haven't
  been run on those yet.

## Repository

```
src/PxWebAiSearch.Api/   search-api (.NET, FastEndpoints)
tests/                   its unit tests: dotnet test tests/PxWebAiSearch.Tests
pxwebapi/                the PxWebApi image: the fork's image with this repo's config (pxwebapi/README.md)
deploy/                  the stack people run, zipped by each release (deploy/README.md)
dev/                     running it from source, and stand-ins for the models (dev/README.md)
.github/workflows/       the release: images on ghcr.io, and the zip
```

## Licence

Apache License 2.0: [LICENSE](LICENSE) and [NOTICE](NOTICE). The knowledge base the stack runs is not part of it:
its images come under their own terms ([deploy/LICENSE-knowledge-base.txt](deploy/LICENSE-knowledge-base.txt)).
