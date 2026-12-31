# 0046 · Goal

`/bible` is the start page (`/` redirects there, and so do login and logout), but it holds only the book and chapter picker. Everything else is behind two header menus: 8 entries behind the logo and, for an admin, 23 behind the button on the right in one long list. A new visitor does not see that a vocabulary trainer, a grammar search or colour layers exist. A returning user has to open three pages to learn where they stopped reading, how many cards are due and what they noted last.

End state:

- **Everyone** sees the picker and below it the available features as cards with one line of explanation.
- **Signed-in users** also see where to continue reading, due vocabulary cards, their streak, the last four weeks and their latest notes.
- **Maintainers** get a second tab "Pflege" with all maintainer shortcuts; the review shortcuts show how many items are open. Admins find their pages there in a group of their own.
- Header menus and dashboard come from one list, so a new page appears in both.

## Out of scope

- Removing or reordering the header menus.
- Goals, reminders, badges, comparison with other users.
- Cards the user can move or hide.
- Recent AI runs, seed state and data quality findings in the maintainer tab (offered, not chosen).
- Statistics about anonymous readers.
