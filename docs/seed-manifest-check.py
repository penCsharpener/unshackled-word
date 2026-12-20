"""Checks (and with --fix recomputes) the hashes in assets/seed/manifest.json. See docs/seed-manifest.md. Run from the repository root."""
import csv
import hashlib
import json
import os
import sys

MANIFEST = "assets/seed/manifest.json"
BASE_TEXT = "assets/"


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def seed_version(files):
    text = "".join(f"{f['path']}\t{f['sha256']}\n" for f in files)
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def records(path):
    with open(path, encoding="utf-8", newline="") as f:
        return sum(1 for _ in csv.reader(f)) - 1


def kinds(manifest):
    """Every section with a file list (morphology, mappings, lxx, composition, strongsGerman, revision, tsk, ...), so a new kind is checked without a script change."""
    return [name for name, value in manifest.items() if isinstance(value, dict) and isinstance(value.get("files"), list)]


def file_path(kind, entry):
    folder = kind.get("folder")
    return f"assets/{folder}/{entry['path']}" if folder else f"assets/seed/{entry['path']}"


def main():
    fix = "--fix" in sys.argv
    with open(MANIFEST, encoding="utf-8", newline="") as f:
        text = f.read()
    manifest = json.loads(text)
    problems = 0
    replacements = []

    def expect(label, actual, recorded, replace=True):
        nonlocal problems
        if actual != recorded:
            problems += 1
            print(f"MISMATCH {label}: manifest {recorded} actual {actual}")
            if replace:
                replacements.append((recorded, actual))

    base = manifest["baseText"]
    base_path = BASE_TEXT + base["file"]
    expect("baseText.sha256", sha256(base_path), base["sha256"])

    for name in kinds(manifest):
        kind = manifest[name]
        lists = [kind["files"]] + ([kind["anchorFiles"]] if kind.get("anchorFiles") else [])
        for entries in lists:
            for entry in entries:
                path = file_path(kind, entry)
                if not os.path.isfile(path):
                    problems += 1
                    print(f"MISSING {name}: {path}")
                    continue
                expect(f"{name} sha256 {entry['path']}", sha256(path), entry["sha256"])
                expect(f"{name} rows {entry['path']}", records(path), entry["rows"], replace=False)
        # seedVersion is computed from the manifest's own hashes, after the file hashes were checked above
        entries = kind["files"] + (kind.get("anchorFiles") or [])
        expected = seed_version(entries)
        expect(f"{name}.seedVersion", expected, kind["seedVersion"])

    if problems == 0:
        print("manifest is consistent")
        return 0
    if not fix:
        print(f"{problems} problem(s); run with --fix to recompute hashes (rows, words, exportedAt are never touched)")
        return 1

    # --fix: file hashes first (they feed the seedVersion), so recompute the seedVersions from the fixed hashes.
    for old, new in replacements:
        if old in text and not old.isdigit():
            text = text.replace(old, new)
    manifest = json.loads(text)
    for name in kinds(manifest):
        kind = manifest[name]
        new_version = seed_version(kind["files"] + (kind.get("anchorFiles") or []))
        if kind["seedVersion"] != new_version:
            text = text.replace(kind["seedVersion"], new_version)
    with open(MANIFEST, "w", encoding="utf-8", newline="") as f:
        f.write(text)
    print("hashes recomputed; review git diff assets/seed/manifest.json")
    return 0


sys.exit(main())
