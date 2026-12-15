"""First-start steps that talk to the stack's own APIs, run by setup.ps1 inside the compose network:

    docker compose run --rm setup kb          makes the knowledge base's folder and an API key for
                                              search-api; prints KB_FOLDER_ID=... and KB_API_KEY=...
                                              on stdout (and nothing else) for setup.ps1 to put in .env
    docker compose run --rm setup reindex     POST /api/reindex, followed until it is done: PxWebApi's
                                              menu and search index, then AI search in every language
                                              (--if-missing: only if AI search has no index yet;
                                              --fresh: embed every table again, after changing the embedder)
    docker compose run --rm setup search "Hvor mange kvinder bor i Sengeløse?"
                                              one AI search, to see that it all works
    docker compose run --rm setup status      what AI search has indexed, for setup's menu
    docker compose run --rm -e CHECK_URL -e CHECK_KEY -e CHECK_MODELS setup check-models
                                              whether an OpenAI-compatible API (CHECK_URL, without /v1)
                                              takes the key and has the models (CHECK_STRICT=1: they
                                              must be listed)

Only the standard library: it runs on Python's slim image. Progress goes to stderr.
"""

import json
import os
import sys
import time
import urllib.error
import urllib.request

KB = "http://kb-api:5259/api"
SEARCH_API = "http://search-api:5300"
FOLDER_NAME = "Tabelkatalog"
KEY_NAME = "search-api"


def log(message):
    print(message, file=sys.stderr, flush=True)


def call(method, url, body=None, timeout=120):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(url, data=data, method=method)
    request.add_header("Accept", "application/json")
    if url.startswith(KB):
        request.add_header("X-Enclave-Id", os.environ["KB_ENCLAVE_ID"])
    elif url.startswith(f"{SEARCH_API}/api/reindex"):
        request.add_header("X-Reindex-Key", os.environ["REINDEX_KEY"])
    if data is not None:
        request.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            text = response.read().decode()
            return response.status, (json.loads(text) if text else None)
    except urllib.error.HTTPError as e:
        text = e.read().decode(errors="replace")
        try:
            return e.code, json.loads(text)
        except ValueError:
            return e.code, text


def wait_for(url, name, seconds=600):
    deadline = time.monotonic() + seconds
    while True:
        try:
            if call("GET", url, timeout=5)[0] == 200:
                return
        except (urllib.error.URLError, OSError):
            pass
        if time.monotonic() > deadline:
            sys.exit(f"{name} did not answer at {url} within {seconds} s (docker compose logs {name})")
        time.sleep(2)


def kb():
    wait_for("http://kb-api:5259/health", "kb-api")
    status, folders = call("GET", f"{KB}/folders")
    if status != 200:
        sys.exit(f"Listing the knowledge base's folders failed ({status}): {folders}")
    folder = next((f for f in folders if f["name"] == FOLDER_NAME and f.get("parentId") is None), None)
    if folder:
        log(f"The knowledge base already has the folder {FOLDER_NAME}.")
    else:
        status, folder = call("POST", f"{KB}/folders", {"name": FOLDER_NAME})
        if status != 200:
            sys.exit(f"Making the folder {FOLDER_NAME} failed ({status}): {folder}")
        log(f"Made the folder {FOLDER_NAME} in the knowledge base.")

    status, created = call("POST", f"{KB}/api-keys", {"name": KEY_NAME})
    if status != 200:
        sys.exit(f"Making an API key failed ({status}): {created}")
    log(f"Made the API key {KEY_NAME} in the knowledge base.")
    print(f"KB_FOLDER_ID={folder['id']}")
    print(f"KB_API_KEY={created['key']}")


def status():
    code, answer = call("GET", f"{SEARCH_API}/api/reindex")
    if code != 200:
        sys.exit(f"GET /api/reindex failed ({code}): {answer}")
    return answer


def reindex(if_missing, fresh):
    wait_for(f"{SEARCH_API}/health", "search-api")
    now = status()
    if if_missing and now["live"]:
        for language, index in now["live"].items():
            log(f"AI search has an index already: {language}, {index['tables']} tables (setup reindex updates it).")
        return
    if if_missing and now.get("running"):
        # search-api indexes on its own as soon as the knowledge base is set up.
        run = now["running"]
    else:
        code, run = call("POST", f"{SEARCH_API}/api/reindex" + ("?fresh=true" if fresh else ""))
        if code != 202:
            sys.exit(f"POST /api/reindex failed ({code}): {run}")
    follow(run["id"])


def follow(run_id):
    log("Indexing: every table is read and embedded, which takes a few minutes ...")
    last = None
    deadline = time.monotonic() + 3 * 3600
    while True:
        now = status()
        run = next((r for r in now["finished"] if r["id"] == run_id), None)
        if run:
            break
        current = now.get("running") or {}
        if not current and not now.get("queued"):
            sys.exit("search-api restarted before the indexing was done. Run setup reindex again.")
        step = current.get("step") if current.get("id") == run_id else "waiting for another run to finish"
        if step and step != last:
            log(f"  {step}")
            last = step
        if time.monotonic() > deadline:
            sys.exit("The indexing was not done within three hours (docker compose logs search-api kb-api)")
        time.sleep(3)

    for problem in run["problems"]:
        log(f"  ! {problem}")
    for language, result in run["languages"].items():
        log(f"  {language}: {result['outcome']}, {result['tables']} tables")
        if result["skipped"]:
            log(f"    ! left out, because PxWebApi could not read them: {', '.join(result['skipped'])}")
        if result.get("error"):
            log(f"    ! {result['error']}")
    if run["state"] != "completed":
        sys.exit("Not everything could be indexed. Whatever AI search had before is still searched.\n"
                 "See README.md, \"When something goes wrong\".")
    log("Done: keyword search and AI search are up to date.")


def search(question):
    wait_for(f"{SEARCH_API}/health", "search-api")
    if not question:
        # The default question is Danish, so it only tells something about Danish tables.
        if "da" not in status()["live"]:
            log("Skipped: the test question is Danish, and there are no Danish tables.")
            return
        question = "Hvor mange kvinder bor i Sengeløse?"
    started = time.monotonic()
    try:
        code, answer = call("POST", f"{SEARCH_API}/api/search", {"query": question})
    except OSError as e:
        sys.exit(f"The search gave no answer within 120 s ({e}). See docker compose logs search-api kb-api.")
    if code != 200:
        sys.exit(f"The search failed ({code}): {answer}")
    seconds = time.monotonic() - started
    log(f"{question}  ({seconds:.1f} s)")
    if seconds > 30:
        log("  ! Slower than the 30 s PxWeb waits for AI search: visitors would get keyword search instead.")
    log(f"  intent: {answer['intent']['query']}  |  {', '.join(answer['intent']['keywords'])}")
    for table in answer["tables"][:5]:
        log(f"  {table['code']:<10} {table['score']:.3f}")
    if not answer["tables"]:
        sys.exit("The search found no tables.")


def show_status():
    try:
        code, now = call("GET", f"{SEARCH_API}/api/reindex", timeout=5)
    except (urllib.error.URLError, OSError):
        print("AI search: not answering")
        return
    if code != 200:
        print(f"AI search: not answering ({code})")
        return
    if not now["live"]:
        print("AI search: no index yet")
    for language, index in now["live"].items():
        built = index.get("builtAt", "")[:16].replace("T", " ")
        print(f"AI search: {language}, {index['tables']} tables, updated {built} UTC")
    if now.get("running"):
        print("AI search: updating now")


def check_models():
    url = os.environ.get("CHECK_URL", "").rstrip("/") + "/v1"
    wanted = os.environ.get("CHECK_MODELS", "").split()
    request = urllib.request.Request(f"{url}/models")
    request.add_header("Authorization", f"Bearer {os.environ.get('CHECK_KEY', '')}")
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            listed = {m.get("id") for m in json.loads(response.read().decode() or "{}").get("data", [])}
    except urllib.error.HTTPError as e:
        if e.code in (401, 403):
            sys.exit(f"{url} refused the key ({e.code}).")
        sys.exit(f"{url}/models answered {e.code}: is the address right, without /v1?")
    except (urllib.error.URLError, OSError, ValueError) as e:
        sys.exit(f"{url} could not be reached from Docker: {e}. Behind a web proxy: README.md, \"Behind a web proxy\".")
    # An empty list says nothing: some gateways don't list their models.
    missing = [m for m in wanted if listed and m not in listed]
    if missing and os.environ.get("CHECK_STRICT") == "1":
        sys.exit(f"The key works, but has no access to {', '.join(missing)}.")
    print("The key works" + (f", but {', '.join(missing)} isn't listed: check the name." if missing else "."))


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else ""
    if command == "kb":
        kb()
    elif command == "reindex":
        reindex("--if-missing" in sys.argv[2:], "--fresh" in sys.argv[2:])
    elif command == "search":
        search(" ".join(sys.argv[2:]))
    elif command == "status":
        show_status()
    elif command == "check-models":
        check_models()
    else:
        sys.exit(__doc__)
