import json
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parents[1]
VALID_PERMISSIONS = {"storage", "tabs", "notifications", "alarms"}
VALID_SETTING_TYPES = {"toggle", "select", "text", "number", "button"}
EXPECTED = {"tab-manager", "focus-timer", "web-customizer", "translate-assistant"}

folders = {
    p.name for p in ROOT.iterdir()
    if p.is_dir() and (p / "manifest.json").is_file()
}
assert folders == EXPECTED, f"unexpected plugin folders: {folders}"

for folder_name in sorted(EXPECTED):
    folder = ROOT / folder_name
    manifest = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))

    assert re.fullmatch(r"[A-Za-z0-9._-]{1,64}", manifest["id"]), f"{folder_name}: invalid id"
    assert manifest["id"] == folder_name, f"{folder_name}: folder and id must match"
    assert manifest["apiVersion"] == 1, f"{folder_name}: API v1 required"
    assert manifest["version"] == "1.0.0", f"{folder_name}: unexpected version"
    assert manifest["enabled"] is False, f"{folder_name}: must require manual activation"
    assert set(manifest.get("permissions", [])).issubset(VALID_PERMISSIONS), f"{folder_name}: unknown permission"

    settings = manifest.get("settings", [])
    keys = [item["key"] for item in settings]
    assert len(keys) == len(set(keys)), f"{folder_name}: duplicate setting key"
    for item in settings:
        assert item["type"] in VALID_SETTING_TYPES, f"{folder_name}: invalid setting type"
        if item["type"] != "button":
            assert "default" in item, f"{folder_name}: missing setting default"
        if item["type"] == "select":
            choices = [option["value"] for option in item.get("options", [])]
            assert choices and item["default"] in choices, f"{folder_name}: invalid select options"

    referenced = list(manifest.get("js", [])) + list(manifest.get("css", []))
    if manifest.get("background"):
        referenced.append(manifest["background"])

    total = 0
    javascript_files = []
    for relative in referenced:
        rel = pathlib.PurePosixPath(relative)
        assert not rel.is_absolute() and ".." not in rel.parts, f"{folder_name}: unsafe path {relative}"
        file_path = folder.joinpath(*rel.parts)
        assert file_path.is_file(), f"{folder_name}: missing file {relative}"
        size = file_path.stat().st_size
        assert size <= 2 * 1024 * 1024, f"{folder_name}: file too large {relative}"
        total += size
        if file_path.suffix == ".js":
            javascript_files.append(file_path)
    assert total <= 6 * 1024 * 1024, f"{folder_name}: total plugin size too large"

    for source_path in javascript_files:
        source = source_path.read_text(encoding="utf-8")
        for forbidden in (
            "innerHTML", "document.write(", "eval(", "new Function(",
            "XMLHttpRequest", "WebSocket(", "fetch("
        ):
            assert forbidden not in source, f"{folder_name}/{source_path.name}: forbidden token {forbidden}"

print("MintLite utility plugins: manifest, path, size, permissions and static safety checks PASS")
