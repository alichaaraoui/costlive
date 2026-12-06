"""Shared helpers for Bronze fetchers (spec 10 §2): polite HTTP and the manifest."""

import hashlib
import json
import time
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
BRONZE = REPO / "data" / "bronze"
USER_AGENT = "CostLive-data-fetch/1.0 (construction cost research)"
PAUSE_SECONDS = 1.0


def http(url: str, data: bytes | None = None, headers: dict | None = None, opener=None) -> bytes:
    """GET (or POST when data is given) and return the body; pauses afterwards to stay polite."""
    request = urllib.request.Request(url, data=data, headers={"User-Agent": USER_AGENT, **(headers or {})})
    with (opener or urllib.request.build_opener()).open(request, timeout=60) as response:
        body = response.read()
    time.sleep(PAUSE_SECONDS)
    return body


def write_bronze(source: str, name: str, payload: bytes, request: dict, rows: int) -> Path:
    """Write one raw file under data/bronze/<source>/ and record it in that folder's manifest.json."""
    folder = BRONZE / source
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / name
    path.write_bytes(payload)

    manifest_path = folder / "manifest.json"
    manifest = json.loads(manifest_path.read_text()) if manifest_path.exists() else []
    manifest = [entry for entry in manifest if entry["file"] != name]
    manifest.append({
        "file": name,
        "source": source,
        "request": request,
        "fetched_at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "rows": rows,
        "sha256": hashlib.sha256(payload).hexdigest(),
    })
    manifest_path.write_text(json.dumps(sorted(manifest, key=lambda e: e["file"]), indent=2))
    return path
