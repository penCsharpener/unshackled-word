# 0046 · Decisions

## Confirmed by the maintainer (2026-12-31)

- The picker stays on the dashboard, near the top.
- Personal stats: continue reading with progress, vocabulary, activity and streak, notes and pace.
- Maintainer tab: shortcuts with open counts.
- Admin pages are a group in the maintainer tab, visible to admins only.
- Anonymous visitors see links to available features only, no locked cards.

## Plan assumptions (change them in the review of the draft)

| Assumption | Row |
|---|---|
| `/bible` stays the address; the tab is in the URL (`?tab=maintainer`), so it can be bookmarked | 0046.2f |
| Language, theme and sign-out stay in the header menu only: they are switches, not places | 0046.1f |
| Anonymous visitors get one extra card "Anmelden"; it is a link that works for them | 0046.1f |
| Passkeys, password and AI keys are a small group "Konto" at the end | 0046.1f |
| "Lemmata bearbeiten" stays in the first tab, because every account may open it today | 0046.1f |
| A day counts for the streak with one verse read or one card reviewed | 0046.4 |
| Ticks that cover more than one chapter in one step count as progress, not as activity | 0046.4 |

## Findings in the code

- **Most numbers already have an endpoint.** `reading/passes` and `passes/{id}/overview` (progress), `vocab/courses` (due, known, coverage), `notes/mine` (total, newest first). `resumeChapter()` in `lib/reading/resume.ts` already picks the chapter for "Weiterlesen".
- **Reading activity can be derived.** `ReadingPassVerses."ReadAt"` defaults to `now()`, which is the transaction time, so all verses of one tick share one value. No new table or migration is needed.
- **Ticking whole books would falsify it.** In the dev database all 1,533 read verses (50 chapters) carry a single `ReadAt`: one book ticked at once. Counted naively, that is one day with 1,533 verses and a finish date three weeks away.
- **The menus are built in three places:** `AppShell.tsx` (8 entries), `UserMenu.tsx` (up to 17) and `AdminMenu.tsx` (6), each with its own role checks.
- **No endpoint counts open items over all review queues.** The dev database has 267 open proposals, all of mode `lxx-tag`; reader proposals (TSK, speakers, print) are empty there.
- **`AgentVerseProposals` serves two pages.** Rows with `"Language" = 'lxx'` belong to "LXX prüfen", the others to "KI-Vorschläge".
