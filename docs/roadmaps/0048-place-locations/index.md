# Roadmap 0048: Locations of Bible places

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Assumed defaults, findings in the code |
| [03-source-and-licences.md](03-source-and-licences.md) | The dataset, its upstream, files, licences per part |
| [04-matching.md](04-matching.md) | Rule that joins STEP places to the dataset, measured results |
| [05-data-model-and-api.md](05-data-model-and-api.md) | Tables, import step, endpoints |
| [06-map-and-ui.md](06-map-and-ui.md) | Map options compared, screens, proposed components |
| [07-tasks.md](07-tasks.md) | Task table |
| [08-risks.md](08-risks.md) | Risks worth naming before starting |
| [09-open-questions.md](09-open-questions.md) | Questions for the maintainer |
| [10-hand-check.md](10-hand-check.md) | 60 checked matches (task 0048.2) |

## Status (2027-01-02)

Done: all rows (0.33.0 to 0.33.11). 0048.2 closed: the maintainer accepted the AI pre-check of the list in [10](10-hand-check.md) (58 ok, 2 unclear) and left the matching rule unchanged. Written without an interview: the defaults in 02 are assumptions until the maintainer confirms them. Confirmed 2027-01-02: own SVG map without a new dependency, plus a link to OpenStreetMap; the three components.

### Found in the review (0048.6)

- Fixed: regions were shown with the name of the point that stands for them, such as "Heute: Jerusalem" for Judea and "Heute: Ain Shams" for Egypt. They now say "Ungefähre Lage bekannt", and a gate of Jerusalem says "In Jerusalem" ([05](05-data-model-and-api.md), [06](06-map-and-ui.md)). The step `place-locations` has to run once more in every installation that imported with 0.33.0 to 0.33.8.
- Fixed: an overlong `type` in the dataset would have stopped the import; it is now left out.

### Deviations from the plan

- 6,969 matches instead of about 6,860 with the rule as planned, 618 secure places instead of 614; the cause is not known, the matches were checked against the dataset ([04](04-matching.md)). With the Moab exception: 7,117 matches, 619 secure places.
- 15 places with an OpenStreetMap point instead of 19. Four of them stay `disputed` instead of `unknown`, because `unknown` would hide the dispute; no point is stored either way.
- Moab has a key exception (maintainer, 0.33.10), because neither id nor name leads to "Moab 1". 148 of its 160 verses match; 11 are not listed for that place, and in Num 22:36 the dataset lists the city instead.
- A search area reads "Im Umkreis von … um …" instead of "Heute: …"; `candidates` is empty for a secure place; names on the map that would cover another name or a pin are left out.
- Suggestions of a disputed place are names of the dataset, also where a suggestion means only the area around that location.
- Not tested: starting the step from `/edit/setup` in the browser, which needs an admin login. It ran from the SeedDb CLI.
