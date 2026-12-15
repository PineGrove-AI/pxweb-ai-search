# PxWeb AI Search

Statistics offices publish thousands of tables with [PxWeb 2](https://github.com/PxTools/PxWeb2), whose keyword
search only finds them for people who know the tables' own words. AI search lets people ask in plain language,
such as "Hvor mange kvinder bor i Sengeløse?", and gives them the tables that answer it. It sits next to keyword
search as a toggle, works with PX files and CNMM databases, and falls back to keyword search if it fails.

AI search is a plugin for PxWebApi. This repository is that plugin, and a demo stack that shows it in a real PxWeb.

## Moving parts

```mermaid
flowchart LR
    web["PxWeb 2"] --> api["PxWebApi"] -- "/plugins/ai-search/" --> search["search-api"] --> kb["Knowledge base"]
    search --> models["Chat and embedding models"]
    kb --> models
    search -. "reads the tables" .-> api
```

| Part | What it does |
|---|---|
| **search-api**, the plugin | Turns a question into a search intent, finds the tables in the knowledge base, and keeps its index of PxWebApi's tables up to date |
| **Knowledge base** | Searches the tables with vectors and keywords, and reranks |
| **Chat and embedding models** | OpenAI's, or your own behind an OpenAI-compatible API |
| **PxWebApi**, **PxWeb 2** with plugins | List and forward the plugin, and show the search mode toggle |

**PxWeb and PxWebApi are temporary here.** Their plugin system isn't upstream yet, so the demo stack runs
PineGrove's forks ([PxWebApi](https://github.com/PineGrove-AI/PxWebApi), [PxWeb2](https://github.com/PineGrove-AI/PxWeb2)),
each change to be offered upstream. Once merged, the demo stack can go, and search-api runs next to any PxWebApi.

## Where to start

| You want to | Read |
|---|---|
| See what it is, on your own computer | [Try it on your laptop](demo-stack/README.md#try-it-on-your-laptop) |
| Run it for other people, on a server | [Run it on a server](demo-stack/README.md#run-it-on-a-server) |
| Add AI search to the PxWeb you already run | [Your own PxWeb](demo-stack/README.md#your-own-pxweb) |
| Understand or change how search works | [src/PxWebAiSearch.Api/](src/PxWebAiSearch.Api/README.md) |
| Develop: run from source, test, release | [demo-stack/dev/](demo-stack/dev/README.md) |

## Repository

```
src/PxWebAiSearch.Api/     search-api, the plugin (.NET)
tests/                     its unit tests
compose.yml, .env.example  the plugin with what it needs: search-api and the knowledge base
setup/                     setup.py: knowledge base setup, reindexing, a test search
demo-stack/                PxWeb with AI search, until upstream has the plugin system
.github/workflows/         the release
```

## Licence

Apache License 2.0: [LICENSE](LICENSE) and [NOTICE](NOTICE). The knowledge base is not part of it: its images
come under their own terms ([LICENSE-knowledge-base.txt](LICENSE-knowledge-base.txt)).
