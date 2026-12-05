#!/usr/bin/env python3
"""Publish the Riffover song catalog to Cloudflare R2 (served at https://content.riffover.com).

    python tools/catalog/publish.py <songs folder> [--dry-run]

Reads tools/catalog/songs.json, hashes every listed file under <songs folder>, writes
catalog/v1/catalog.json and uploads whatever changed (an object whose size and sha256 already
match the live catalog's entry is skipped), then the catalog last, so it never names a file that isn't there yet.

Credentials come from the environment, never from files:
  CLOUDFLARE_ACCOUNT_ID, and either CLOUDFLARE_API_TOKEN (R2 edit) or
  CLOUDFLARE_GLOBAL_API_KEY + CLOUDFLARE_EMAIL.
Standard library only.
"""

import hashlib
import json
import os
import struct
import sys
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone

BUCKET = "riffover-content"
PUBLIC = "https://content.riffover.com"
CATALOG_KEY = "catalog/v1/catalog.json"
HERE = os.path.dirname(os.path.abspath(__file__))

CONTENT_TYPES = {
    ".ogg": "audio/ogg",
    ".mid": "audio/midi",
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".txt": "text/plain; charset=utf-8",
    ".json": "application/json",
}


def ogg_duration(path):
    """Length of an Ogg Vorbis file: last page's granule position / sample rate."""
    with open(path, "rb") as f:
        data = f.read()
    i = data.find(b"\x01vorbis")
    if i < 0:
        return None
    rate = struct.unpack_from("<I", data, i + 12)[0]
    last = data.rfind(b"OggS")
    if last < 0 or rate <= 0:
        return None
    granule = struct.unpack_from("<q", data, last + 6)[0]
    return round(granule / rate, 3)


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def auth_headers():
    token = os.environ.get("CLOUDFLARE_API_TOKEN")
    if token:
        return {"Authorization": f"Bearer {token}"}
    key, email = os.environ.get("CLOUDFLARE_GLOBAL_API_KEY"), os.environ.get("CLOUDFLARE_EMAIL")
    if key and email:
        return {"X-Auth-Key": key, "X-Auth-Email": email}
    sys.exit("Set CLOUDFLARE_API_TOKEN, or CLOUDFLARE_GLOBAL_API_KEY and CLOUDFLARE_EMAIL.")


def published_files():
    """(path, sha256, size) of every file the live catalog lists; those are already uploaded."""
    req = urllib.request.Request(f"{PUBLIC}/{CATALOG_KEY}", headers={"User-Agent": "riffover-catalog-publisher",
                                                                     "Cache-Control": "no-cache"})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            live = json.load(r)
    except (urllib.error.URLError, ValueError):
        return set()
    return {(f["path"], f["sha256"], f["size"]) for s in live.get("songs", []) for f in s.get("files", {}).values()}


def upload(key, body, content_type, cache):
    account = os.environ.get("CLOUDFLARE_ACCOUNT_ID") or sys.exit("Set CLOUDFLARE_ACCOUNT_ID.")
    url = (f"https://api.cloudflare.com/client/v4/accounts/{account}/r2/buckets/{BUCKET}/objects/"
           + urllib.parse.quote(key, safe="/"))
    headers = {**auth_headers(), "Content-Type": content_type, "Cache-Control": cache}
    req = urllib.request.Request(url, data=body, method="PUT", headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=300) as r:
            ok = json.load(r).get("success", False)
    except urllib.error.HTTPError as e:
        sys.exit(f"upload {key} failed: HTTP {e.code} {e.read()[:300]!r}")
    if not ok:
        sys.exit(f"upload {key} failed")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    dry = "--dry-run" in sys.argv
    if len(args) != 1 or not os.path.isdir(args[0]):
        sys.exit(__doc__)
    root = args[0]
    with open(os.path.join(HERE, "songs.json"), encoding="utf-8") as f:
        spec = json.load(f)

    songs, files = [], []
    for s in spec["songs"]:
        folder = os.path.join(root, s["folder"])
        entry_files = {}
        for role, name in s["files"].items():
            path = os.path.join(folder, name)
            if not os.path.isfile(path):
                sys.exit(f"{s['id']}: missing {path}")
            ext = os.path.splitext(name)[1].lower()
            key = f"songs/{s['id']}/{role}{ext}"
            digest, size = sha256(path), os.path.getsize(path)
            entry_files[role] = {"path": key, "size": size, "sha256": digest}
            files.append((key, path, size, digest, CONTENT_TYPES.get(ext, "application/octet-stream")))
        durations = [ogg_duration(os.path.join(folder, s["files"][r])) for r in ("song", "guitar") if r in s["files"]]
        lic = spec["licenses"][s["license"]]
        songs.append({
            "id": s["id"],
            "title": s["title"],
            "artist": s["artist"],
            "durationSec": max(d for d in durations if d) if any(durations) else None,
            "license": {"id": s["license"], "name": lic["name"], "url": lic["url"]},
            "credit": s["credit"],
            "source": s["source"],
            "files": entry_files,
        })

    catalog = {
        "version": 1,
        "updated": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "base": PUBLIC,
        "songs": songs,
    }
    body = (json.dumps(catalog, indent=2, ensure_ascii=False) + "\n").encode("utf-8")

    live = published_files()
    uploaded = skipped = 0
    for key, path, size, digest, ctype in files:
        if (key, digest, size) in live:
            skipped += 1
            continue
        print(f"{'would upload' if dry else 'upload'} {key} ({size:,} bytes)")
        if not dry:
            with open(path, "rb") as f:
                # Song files never change in place (a new version gets a new id), so cache them long.
                upload(key, f.read(), ctype, "public, max-age=31536000, immutable")
        uploaded += 1

    print(f"{'would upload' if dry else 'upload'} {CATALOG_KEY} ({len(songs)} songs)")
    if not dry:
        upload(CATALOG_KEY, body, "application/json", "public, max-age=300")
    print(f"done: {uploaded} uploaded, {skipped} unchanged. {PUBLIC}/{CATALOG_KEY}")


if __name__ == "__main__":
    main()
