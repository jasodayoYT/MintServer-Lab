import json
import pathlib
import re

root = pathlib.Path(__file__).resolve().parents[1]
manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))

assert re.fullmatch(r"[A-Za-z0-9._-]{1,64}", manifest["id"]), "invalid plugin id"
assert manifest["apiVersion"] == 1, "MintLite API v1 is required"
assert manifest["enabled"] is False, "plugin must require explicit user activation"
assert manifest["matches"] == ["https://www.youtube.com/*", "https://youtube.com/*"]
assert set(manifest["permissions"]).issubset({"storage", "tabs", "notifications", "alarms"})

settings = manifest["settings"]
keys = [item["key"] for item in settings]
assert len(keys) == len(set(keys)), "duplicate setting key"
for item in settings:
    assert item["type"] in {"toggle", "select", "text", "number", "button"}
    assert "default" in item

files = manifest.get("js", []) + manifest.get("css", [])
for relative in files:
    path = pathlib.PurePosixPath(relative)
    assert not path.is_absolute() and ".." not in path.parts, f"unsafe path: {relative}"
    full = root.joinpath(*path.parts)
    assert full.is_file(), f"missing referenced file: {relative}"
    assert full.stat().st_size <= 2 * 1024 * 1024, f"file too large: {relative}"
assert sum(root.joinpath(*pathlib.PurePosixPath(f).parts).stat().st_size for f in files) <= 6 * 1024 * 1024

source = (root / "content.js").read_text(encoding="utf-8")
for forbidden in ("innerHTML", "document.write(", "eval(", "new Function(", "XMLHttpRequest", "WebSocket(", "fetch("):
    assert forbidden not in source, f"unexpected API or unsafe operation: {forbidden}"

print("MintLite plugin manifest and static safety checks: PASS")