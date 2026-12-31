# 0046 · Layout

Draft: [click-dummy.html](click-dummy.html), with a switch for anonymous, new user, user, maintainer and admin.

## Tab "Übersicht" (no tab bar unless the user is a maintainer)

| Block | Anonymous | Signed in, no data | Signed in |
|---|---|---|---|
| Three cards: Weiterlesen, Vokabeln, Serie | – | two cards that explain the first step, no zeros | yes |
| Picker (`BookChapterPicker mode="inline"`) | yes | yes | yes |
| Letzte 4 Wochen, Meine Notizen | – | – | yes |
| Links | Studieren, Mit Konto | Meine Inhalte, Studieren, Konto | same |

- **Weiterlesen:** chapter from `resumeChapter()`, progress bar, verses read of total, finished books, estimated finish, button. All read: "Durchgang abschließen" linking to `/reading`.
- **Vokabeln:** sum of due cards, then one line per course that has cards (due, known, coverage), button to `/learn`.
- **Serie:** current and longest streak, today's numbers. A streak of 0 reads "Heute noch nichts", without reproach.
- **Letzte 4 Wochen:** two small bar rows (verses, cards), each with its own scale, never one chart with two axes. Hover and focus tip per day, table in a `<details>`.
- **Meine Notizen:** total and the three newest (reference and first line), link to `/notes`.
- The existing notice for an installation without Bible text and its setup link stay above everything.

## Tab "Pflege" (Admin, Maintainer)

| Group | Entries |
|---|---|
| Prüfen (with count) | KI-Vorschläge, LXX prüfen, Notizen prüfen, Sprecher prüfen, TSK-Vorschläge, Druckvorschläge |
| Bearbeiten | Vokabeln bearbeiten, Stapel-Ersetzung |
| Daten | Datenqualität, Wartung, Import/Export Daten |
| Administration (admin only) | Benutzer, Benutzer anlegen, Einladungen, Admin-Protokoll, Einstellungen, Ersteinrichtung |

The order inside a group is fixed; a zero is shown muted. Sorting by count would move the shortcuts around.

## One list of pages

`lib/nav/navItems.ts` holds key, address, label key, description key, group, required role and the place in the header (logo menu, user menu or administration section). `AppShell`, `useAdminMenuItems` and `UserMenu` build their entries from it, in today's order; the dashboard groups the same entries. The role checks move there and call `hasWriteRole` and `isAdmin` as before.

## Components

Reused: `Tabs`, `ProgressBar`, `BookChapterPicker`, `Button`, `EmptyState`. `StatTile` does not fit: it is one number with a severity border, without room for a bar and a button.

New, to be registered in `Components.md`:

| Component | Purpose |
|---|---|
| `NavCard` | Link card: label, description, optional count |
| `DashboardCard` | Frame of a stat card: heading, main line, details, action, loading and error state |
| `DayBars` | Bars per day for one measure, with tip and keyboard focus |

Each card runs its own query and re-renders alone; `BiblePage` holds only the tab. A failed card shows a short message with "Erneut versuchen"; the picker and links never wait for a query. Below 60rem the cards stack; below 40rem the links are two columns without descriptions.
