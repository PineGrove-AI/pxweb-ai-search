# PxWeb AI Search

Statistics offices publish thousands of tables with [PxWeb 2](https://github.com/PxTools/PxWeb2), and its keyword
search only finds them for people who know the tables' own words. AI search lets people ask in plain language,
such as "Hvor mange kvinder bor i Sengeløse?", and gives them the tables that answer it. It sits next to
PxWeb's keyword search as a search mode toggle, works with PX files and CNMM databases, and falls back to
keyword search if it fails.

AI search is a plugin for PxWebApi. This repository is that plugin, and a demo stack to show it in a real PxWeb.

## Moving parts

```mermaid
flowchart LR
    user(["People in a browser"])
    data[("PX files or<br/>a CNMM database")]
    models(["Chat and embedding models<br/>OpenAI, or your own"])

    subgraph pxweb ["PxWeb: from the forks, for now"]
        web["<b>PxWeb 2</b><br/>search mode toggle"]
        api["<b>PxWebApi</b><br/>lists and forwards plugins"]
    end

    subgraph plugin ["AI search plugin: compose.yml"]
        search["<b>search-api</b><br/>question to table codes"]
        llm["<b>LiteLLM</b><br/>model router"]
        kb[("<b>Knowledge base</b><br/>one record per table")]
    end

    user --> web
    web -- "keyword and AI search" --> api
    api -- "reads" --> data
    api -- "/plugins/ai-search/" --> search
    search -. "reads the tables" .-> api
    search -- "search intent" --> llm
    search -- "retrieval" --> kb
    kb -- "embeddings" --> llm
    llm --> models

    style pxweb stroke-dasharray: 5 5
```

The dashed box is temporary: once upstream PxWebApi and PxWeb 2 have the plugin system, the plugin runs next to
theirs.

| Part | What it does | Where |
|---|---|---|
| **search-api**, the plugin | Turns a question into a search intent with a chat model, finds the tables in the knowledge base, and keeps a catalogue of PxWebApi's tables up to date | [src/PxWebAiSearch.Api/](src/PxWebAiSearch.Api/README.md) |
| **Knowledge base** | Searches one record per table with vectors and keywords, and reranks if it has a reranker. PineGrove's images, under [their own terms](LICENSE-knowledge-base.txt): free to use, also in production, but not open source | Images, run by [compose.yml](compose.yml) |
| **LiteLLM** | Routes every model call: to OpenAI by default, or to your own models behind an OpenAI-compatible API | [litellm/](litellm/) |
| **PxWebApi** with plugins | Lists AI search in `/config`, forwards `/plugins/ai-search/` to search-api, and is where search-api reads the tables from | [demo-stack/pxwebapi/](demo-stack/pxwebapi/README.md) |
| **PxWeb 2** with plugins | Shows the search mode toggle: keyword search or AI search | [demo-stack/deploy/pxweb/](demo-stack/deploy/pxweb/) |

**PxWeb and PxWebApi are temporary here.** Their plugin system isn't in upstream yet, so the
[demo stack](demo-stack/README.md) runs PineGrove's forks ([PxWebApi](https://github.com/PineGrove-AI/PxWebApi),
[PxWeb2](https://github.com/PineGrove-AI/PxWeb2)), each change offered upstream on a branch of its own. Once
they are merged, PxWeb's hosting leaves this repository, and search-api runs next to any upstream PxWebApi,
local or remote.

## Getting started

- **Try it:** download `pxweb-ai-search-<version>.zip` from the [releases](https://github.com/PineGrove-AI/pxweb-ai-search/releases),
  unpack it and run `setup.cmd` (Windows) or `./setup.sh` (macOS, Linux). You need Docker, an OpenAI API key (or
  your own models), and PX files or a CNMM database. Setup asks for the rest and ends with PxWeb on
  <http://localhost:8080> ([demo-stack/deploy/README.md](demo-stack/deploy/README.md)).
- **Run it from source:**

  ```bash
  cat demo-stack/deploy/.env.example demo-stack/dev/.env.example > demo-stack/deploy/.env
  cd demo-stack/deploy && docker compose build && ./setup.sh
  ```

  ([demo-stack/dev/README.md](demo-stack/dev/README.md): ports, tests, stand-ins for the models, a CNMM database).
- **Run the plugin on its own**, next to a PxWebApi with plugins: [compose.yml](compose.yml) runs search-api, LiteLLM
  and the knowledge base, with `PXWEBAPI_URL` in `.env` ([.env.example](.env.example)). Each release has it as
  `pxweb-ai-search-plugin-<version>.zip`. The steps are in
  [src/PxWebAiSearch.Api/README.md](src/PxWebAiSearch.Api/README.md#running-the-plugin).

## Repository

```
src/PxWebAiSearch.Api/   search-api, the plugin (.NET, FastEndpoints)
tests/                   its unit tests: dotnet test tests/PxWebAiSearch.Tests
compose.yml, .env.example  the plugin with what it needs: search-api, LiteLLM and the knowledge base
litellm/                 LiteLLM's settings: openai.yaml, or gateway.yaml for your own models
setup/                   setup.py: the knowledge base's folder and key, reindexing and a test search
demo-stack/              PxWeb with AI search, until upstream has the plugin system. Includes compose.yml
  deploy/                  the stack people run, zipped by each release
  pxwebapi/                the PxWebApi image: the fork's image with the stack's config
  dev/                     running the stack from source, and stand-ins for the models
.github/workflows/       the release: images on ghcr.io, and the zip
```

## Licence

Apache License 2.0: [LICENSE](LICENSE) and [NOTICE](NOTICE). The knowledge base is not part of it: its images
come under their own terms ([LICENSE-knowledge-base.txt](LICENSE-knowledge-base.txt)).
