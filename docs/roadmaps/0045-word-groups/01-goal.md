# Goal

A shared library of word groups ("Sündenwörter", "Flüche", "Christliche Tugenden"): a name, a description and Strong's
numbers. Any colour rule of any layer can use one.

## Decisions of the maintainer (2026-12-30)

- Groups belong to no colour layer.
- Only maintainers (`Admin`, `Maintainer`) create, change and delete groups (replaces an earlier "every user").

## Assumptions (proposed, not objected to)

- Everyone sees every group and can use it in the rules of their own layers.
- Disagreeing with a group: a rule excludes single numbers, or lists its own numbers instead.
- Groups are live: a change colours every rule that uses the group.
- A group that a rule uses cannot be deleted.
- Groups are CC0 data and part of seed export and import.
- A rule still excludes single numbers and single occurrences.

## Out of scope

- Groups inside groups, groups of single occurrences (verse references), suggestions by AI.
- A starter set of groups: content, to be written by the maintainer.
