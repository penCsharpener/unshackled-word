# 0046 · Stats and API

## How the numbers are counted

| Number | Rule |
|---|---|
| Progress, finished books | `reading/passes/{id}/overview` of the active read-through |
| Due, known, coverage | `vocab/courses` as on the page "Lernen" |
| Verses per day | Distinct `HebRefId` per local day over all read-throughs, bulk ticks left out |
| Bulk tick | All rows with the same `PassId` and `ReadAt` that touch more than one chapter (`HebRefId / 1000`) |
| Cards per day | Rows of `VocabReviewLog` per local day |
| Active day | At least one counted verse or one review |
| Current streak | Active days in a row up to today; an empty today does not break it, an empty yesterday does |
| Longest streak | Longest run over the whole history |
| Pace | Counted verses of the active read-through in the last 28 days, divided by the days since its first counted verse (7 to 28) |
| Finish date | Remaining verses divided by pace, shown as month and year; hidden with fewer than 7 active reading days in the window or more than 10 years ahead |

Local day: the browser sends its IANA time zone; SQL groups by `("ReadAt" AT TIME ZONE @TimeZone)::date`. Streak, pace and finish date are pure functions in the domain layer over a list of days, so they are tested without a database.

## `GET api/dashboard/activity?timeZone=Europe/Berlin`

Signed-in users, own data only. An unknown time zone answers 400. Chrome still reports some zones by outdated names (`Asia/Calcutta`, `Europe/Kiev`) that the Postgres image does not know; `PostgresTimeZone` maps them to the current ones.

```json
{
  "today": "2026-12-31",
  "days": [{ "date": "2026-12-04", "verses": 22, "reviews": 12 }],
  "currentStreak": 12,
  "longestStreak": 19,
  "pace": { "versesPerDay": 25.2, "finishMonth": "2029-07" }
}
```

`days` always holds 28 entries, zeros included. `pace` is omitted when the rules above hide it.

## `GET api/maintainer/open-counts`

Admin and Maintainer. One query with one subselect per queue (`speakers` adds two; `lxx` wraps the page query).

| Field | Counts |
|---|---|
| `agent` | `AgentVerseProposals`, `"Status" = 'open'`, every language: all that "KI-Vorschläge" lists over its runs, `lxx-tag` included |
| `lxx` | Sum of `openUnits` of "LXX prüfen" (units with a proposed tag or an open AI proposal), from the page's own query |
| `notes` | `Notes`, `"PublicState" = 'pending'` |
| `speakers` | `SpeakerTagProposals` pending, plus the open AI suggestions the first tab of "Sprecher prüfen" lists |
| `tsk`, `printLayouts` | `TskCurationProposals`, `PrintLayoutProposals`, `"State" = 'pending'` |

Each number must equal what the linked page lists without a filter; where a repository already has that filter, share the SQL fragment instead of writing it again.

Caching: activity and counts are fetched on entry with `staleTime` 0, like the reading queries. No server cache.
