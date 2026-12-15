"""A stand-in for OpenAI's API, to test the stack's OpenAI path without a key (demo-stack/dev/README.md).

Answers /v1/embeddings and /v1/chat/completions the way OpenAI does, and prints one JSON line per
request with what actually arrived (model, dimensions, the request's fields), so a test can check that,
e.g., dimensions=1024 arrives and chat_template_kwargs doesn't.

Embeddings have as many dimensions as asked for (OpenAI's default of 1,536 when not asked), so a
knowledge base that doesn't ask for 1,024 refuses the vectors, as it would with OpenAI.
The vectors are a hash of the text: nothing semantic, but the same text always gives the same vector.
The chat answer is the search intent schema filled from the question: query = the question,
keywords = its longer words, years = every number in it from 1800 to 2099.

With MOCK_VLLM=1 it is vLLM with bge-m3 and a reranker instead: 1,024 dimensions, refuses `dimensions`,
and answers /rerank with the documents in reverse order (compose.mock-vllm.yml).
"""

import hashlib
import itertools
import json
import math
import os
import re
import struct
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

# MOCK_RATE_LIMIT_EVERY=N refuses every Nth embeddings request with 429 and Retry-After: 1, as OpenAI does
# at an account's tokens-per-minute limit: the knowledge base must retry it.
RATE_LIMIT_EVERY = int(os.environ.get("MOCK_RATE_LIMIT_EVERY", "0"))
# MOCK_RATE_LIMIT_WINDOW=S: a spent tokens-per-minute budget. The first 3 embeddings requests pass, then
# every request is refused (429, Retry-After: the seconds left) until S seconds after the first one.
RATE_LIMIT_WINDOW = float(os.environ.get("MOCK_RATE_LIMIT_WINDOW", "0"))
VLLM = os.environ.get("MOCK_VLLM") == "1"
EMBEDDING_REQUESTS = itertools.count(1)
FIRST_EMBEDDING = []


def rate_limited():
    n = next(EMBEDDING_REQUESTS)
    if not FIRST_EMBEDDING:
        FIRST_EMBEDDING.append(time.monotonic())
    if RATE_LIMIT_EVERY and n % RATE_LIMIT_EVERY == 0:
        return True
    return bool(RATE_LIMIT_WINDOW) and n > 3 and time.monotonic() - FIRST_EMBEDDING[0] < RATE_LIMIT_WINDOW


def vector(text, dimensions):
    values = []
    counter = 0
    while len(values) < dimensions:
        digest = hashlib.sha256(f"{counter}:{text}".encode()).digest()
        values.extend(v / 2**31 for v in struct.unpack("<8i", digest))
        counter += 1
    values = values[:dimensions]
    norm = math.sqrt(sum(v * v for v in values)) or 1.0
    return [v / norm for v in values]


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send_json(self, status, body):
        data = json.dumps(body).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        self.send_json(200, {"object": "list", "data": []})

    def read_body(self):
        # The knowledge base sends its rerank requests chunked, without a Content-Length.
        if self.headers.get("Transfer-Encoding", "").lower() != "chunked":
            return self.rfile.read(int(self.headers.get("Content-Length", 0)))
        data = b""
        while size := int(self.rfile.readline().split(b";")[0], 16):
            data += self.rfile.read(size)
            self.rfile.readline()
        self.rfile.readline()
        return data

    def do_POST(self):
        body = json.loads(self.read_body() or b"{}")
        record = {
            "path": self.path,
            "authorization": (self.headers.get("Authorization") or "")[:10],
            "model": body.get("model"),
            "fields": sorted(body.keys()),
        }
        if self.path.endswith("/embeddings"):
            inputs = body["input"] if isinstance(body["input"], list) else [body["input"]]
            dimensions = body.get("dimensions", 1024 if VLLM else 1536)
            record.update(dimensions=body.get("dimensions"), inputs=len(inputs))
            if VLLM and body.get("dimensions") is not None:
                print(json.dumps({**record, "answered": 400}), flush=True)
                self.send_json(400, {"object": "error", "message": "Model does not support matryoshka representation",
                                     "type": "BadRequestError", "code": 400})
                return
            if rate_limited():
                print(json.dumps({**record, "answered": 429}), flush=True)
                data = json.dumps({"error": {"message": "Rate limit reached for text-embedding-3-large on tokens per min (TPM)",
                                             "type": "tokens", "code": "rate_limit_exceeded"}}).encode()
                self.send_response(429)
                self.send_header("Content-Type", "application/json")
                # How long until the budget allows it again; MOCK_NO_RETRY_AFTER=1 leaves the header out, so
                # the client's own backoff decides.
                if not os.environ.get("MOCK_NO_RETRY_AFTER"):
                    left = RATE_LIMIT_WINDOW - (time.monotonic() - FIRST_EMBEDDING[0]) if RATE_LIMIT_WINDOW else 0
                    self.send_header("Retry-After", str(max(1, math.ceil(left))))
                self.send_header("Content-Length", str(len(data)))
                self.end_headers()
                self.wfile.write(data)
                return
            print(json.dumps(record), flush=True)
            self.send_json(200, {
                "object": "list",
                "model": body.get("model"),
                "data": [{"object": "embedding", "index": i, "embedding": vector(str(t), dimensions)}
                         for i, t in enumerate(inputs)],
                "usage": {"prompt_tokens": 1, "total_tokens": 1},
            })
        elif self.path.endswith("/chat/completions"):
            question = next((m["content"] for m in reversed(body["messages"]) if m["role"] == "user"), "")
            if isinstance(question, list):
                question = " ".join(part.get("text", "") for part in question)
            response_format = body.get("response_format") or {}
            record.update(
                response_format=response_format.get("type"),
                schema_strict=(response_format.get("json_schema") or {}).get("strict"),
                temperature=body.get("temperature"),
                max_tokens=body.get("max_tokens") or body.get("max_completion_tokens"),
                chat_template_kwargs=body.get("chat_template_kwargs"),
            )
            print(json.dumps(record), flush=True)
            words = [w.strip("?.,!") for w in question.split() if len(w.strip("?.,!")) > 4]
            years = list(dict.fromkeys(int(y) for y in re.findall(r"(?<![0-9])(1[89][0-9]{2}|20[0-9]{2})(?![0-9])", question)))
            content = json.dumps({"query": question, "keywords": words[:6], "years": years}, ensure_ascii=False)
            self.send_json(200, {
                "id": "chatcmpl-mock",
                "object": "chat.completion",
                "created": int(time.time()),
                "model": body.get("model"),
                "choices": [{"index": 0, "finish_reason": "stop",
                             "message": {"role": "assistant", "content": content}}],
                "usage": {"prompt_tokens": 1, "completion_tokens": 1, "total_tokens": 2},
            })
        elif VLLM and self.path.endswith("/rerank"):
            documents = body["documents"]
            record.update(documents=len(documents), top_n=body.get("top_n"))
            print(json.dumps(record), flush=True)
            order = list(reversed(range(len(documents))))[: body.get("top_n") or len(documents)]
            self.send_json(200, {
                "id": "rerank-mock", "model": body.get("model"), "usage": {"total_tokens": 1},
                "results": [{"index": i, "document": {"text": documents[i]}, "relevance_score": 1 - n / (len(documents) + 1)}
                            for n, i in enumerate(order)],
            })
        else:
            print(json.dumps(record), flush=True)
            self.send_json(404, {"error": {"message": f"mock has no {self.path}"}})


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8000
    print(f"mock OpenAI on :{port}", flush=True)
    ThreadingHTTPServer(("0.0.0.0", port), Handler).serve_forever()
