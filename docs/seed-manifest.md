# Seed manifest: checking and recomputing the hashes

`assets/seed/manifest.json` describes the seed export: per kind (`morphology`, `mappings`, `lxx`, `composition`, `strongsGerman`, and so on) the files with row count and SHA-256, plus one `seedVersion` per kind. The importer and the "Importe" page use it to tell whether the seed changed, so a wrong hash or `seedVersion` makes the app treat the seed as a different version, or flags it as corrupt. Check it after every merge that touched `assets/` or the manifest, and after a manual edit of a seed file.

## What the values mean

| Manifest value | Definition | Files |
|---|---|---|
| `baseText.sha256` | SHA-256 of the raw bytes of the base text file | `assets/elberfelder1871-theword-export.txt` (not under `assets/seed/`) |
| `baseText.words` | number of words the Elb1871 parser finds in that file | not covered by the script below |
| `<kind>.files[].sha256` | SHA-256 of the raw bytes of the file | `assets/seed/<path>`; for `mappings` it is `assets/<folder>/<path>` with `folder` = `Elb1871Mappings` |
| `<kind>.files[].rows` | CSV records (not physical lines: `strongs-german/texts.csv` has multi-line records) | |
| `<kind>.seedVersion` | SHA-256 (hex, lowercase) over the text `path TAB sha256 LF` for every file of the kind, in manifest order | see `SeedVersion.Compute` |
| `morphology.seedVersion` | like above, but over `files` followed by `anchorFiles` | `MorphologyExporter.cs` line 49 |
| `exportedAt` | time of the export, not derived from the data | never checked |

Details that cause false alarms:

- Hash the bytes as they are on disk (`sha256sum`, `hashlib`), never re-encoded or with changed line endings. The repo uses LF.
- The `seedVersion` text has a trailing LF after the last line, and the path is exactly the manifest's `path` string (spaces and all, e.g. `morphology/09-1 Samuel.csv`).
- The manifest order is the order used for `seedVersion`. Do not sort.
- `mappings` has no `anchorFiles`; only `morphology` does.

## Check

Run from the repository root. The script is read-only and exits with 1 if anything is wrong.

```bash
python3 -I docs/seed-manifest-check.py
```

The script (`docs/seed-manifest-check.py`) does this:

1. Hash the base text file and compare it with `baseText.sha256`.
2. For each file of every kind in the manifest (every section that has a `files` list, plus `anchorFiles` where present; new kinds are picked up automatically): find it, hash it, compare with `sha256`, count CSV records (minus the header) and compare with `rows`.
3. Recompute every `seedVersion` from the manifest's own `path` and `sha256` values and compare.

If the file hashes all match but a `seedVersion` does not, the `seedVersion` line is stale (typically after a merge conflict resolved to one side). If a file hash does not match, either the file or the manifest line is stale: look at `git log -- <file>` to see which one changed last.

## Recompute

Preferred: re-run the seed export from the maintainer menu, which rewrites the whole manifest.

Manual, when only values are stale and the files are known to be right:

```bash
python3 -I docs/seed-manifest-check.py --fix
```

`--fix` replaces `baseText.sha256`, the `sha256` of every file and every `seedVersion` in place (text replacement, so the formatting and the order stay as they are), and leaves `rows`, `words` and `exportedAt` alone. Review `git diff assets/seed/manifest.json` afterwards: only hash lines should change. Then check `baseText.words` (and `rows` if CSV content changed) by an export run, because the script cannot reproduce the parser's word count.

## After a merge conflict in the manifest

Take either side, then run the check. The file hashes decide which side was right, not the dates; if the check reports only `seedVersion` or `baseText` mismatches, run `--fix`. If it reports file hash mismatches for seed files, one of the merged branches changed seed data without exporting: re-run the export.
