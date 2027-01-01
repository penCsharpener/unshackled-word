# 0047 · Progress and forecast

Pure functions in the domain layer (`BookProgress`), tested without a database. Input: page range, entries, due date, today. Today comes from the browser's time zone as in roadmap 0046.

| Number | Rule |
|---|---|
| Pages read | Distinct pages over all entries inside the reader's range. For a book marked as read: all pages of the range, 100 % |
| New pages of a day | Pages of that day's entries that no earlier day (or "vorher gelesen") covers; re-reading adds nothing, and neither do pages added by marking as read |
| Remaining | Pages of the range minus pages read; 0 for a book marked as read; a given-up book has no remaining pages to plan |
| Window | The last 28 days including today, starting no earlier than the first day with new pages. Today belongs to it only once it has new pages, so the speed does not drop every morning |
| Speed per calendar day | New pages in the window divided by all its days, skipped ones included |
| Speed per reading day | New pages in the window divided by the days with new pages |
| Forecast | Today plus remaining divided by the chosen speed, rounded up to days |
| No forecast | Fewer than 3 reading days in the window, or more than 10 years ahead. The page says which it is |
| Pages per day for the due date | Unread pages at the start of today, divided by the days from today up to and including the due date, rounded up |
| Today's share | New pages of today out of that number |
| Due date passed | "Seit 3 Tagen fällig" and the remaining pages, no daily number |

The forecast per reading day answers "if I read every day from now on"; the one per calendar day "if I go on as before". The page words it that way.

## Worked example (test case)

Book of 300 pages. Monday 1–20, Tuesday nothing, Wednesday 21–50, Thursday (today) 41–60.

- New pages: 20, 0, 30, 10 (41–50 were already read). Read: 60, remaining: 240.
- Per calendar day 60 / 4 = 15: finished in 16 days. Per reading day 60 / 3 = 20: finished in 12 days.
- Due in 9 days: 10 days including today, 250 unread this morning, so 25 pages per day; today 10 of 25.

## Study goal

The same functions over the sum of its books: pages of all ranges, pages read, and per day the new pages of all its readings; a day counts as reading day if any book has new pages. Given-up books leave the totals, books marked as read count with all their pages.

The goal's daily number uses the goal's due date. A book that has its own, earlier date keeps it; the goal page marks books whose own date lies after that of the goal.
