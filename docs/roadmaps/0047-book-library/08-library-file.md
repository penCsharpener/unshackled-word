# 0047 · File of the library

Draft: view "Bibliothek übertragen" in [click-dummy-notes.html](click-dummy-notes.html). An admin downloads the file in the browser and uploads it on the other installation; the server keeps no copy.

## Format

`library-YYYYMMDD-HHmmss.json`, UTF-8, LF:

```json
{
  "format": "unshackled-word.library", "formatVersion": 1,
  "exportedAt": "2027-01-07T18:00:00Z", "appVersion": "0.32.20",
  "books": [{
    "title": "Grundriss der Glaubenslehre", "subtitle": "Ein Beispielbuch",
    "authors": [{ "lastName": "Muster", "firstName": "Johann", "note": null }],
    "publisher": { "name": "Beispielverlag", "place": null },
    "firstPage": 1, "lastPage": 300, "year": 2019, "edition": "2.",
    "description": "…", "isbns": ["9780000000002"]
  }]
}
```

- No ids, no creators, no dates of the entries, nothing about readers. Authors and publishers without a book stay out.
- Books in the order of title and id, so that two exports can be compared.
- The book object is the same in the [file of a user](09-own-data-file.md); reading, checking and matching are one piece of code.

## Which book is the same

The class `LibraryMatcher` decides, in the order of the file. Books added earlier from the same file count as existing.

1. **With ISBN:** if any of its ISBNs exists, the book is dropped. ISBNs are brought to 13 digits first.
2. **Without ISBN:** compared with all books here by title, set of authors (last and first name) and number of pages, ignoring upper and lower case and repeated spaces. Subtitle, publisher and order of the authors do not count. Equal means dropped.
3. Otherwise the book is added. A book with a new ISBN is added even if the title exists; that can be another edition.

Authors are matched by last name, first name and note, publishers by name, as the unique indexes do. What is missing is created; an existing entry is never changed (not even to fill in a place).

## Import

1. **Check the file:** at most 25 MB and 20,000 books, known `format` and `formatVersion`. Otherwise the whole file is refused with a code (`fileTooLarge`, `fileFormat`, `fileVersion`, `tooManyBooks`). The export refuses a library beyond these limits with 409 and the same code, so that every exported file can be imported.
2. **Check every book** with the limits of `LibraryRules`. An invalid book is dropped with the field that is wrong; the others go on.
3. **Preview** (`preview=true`) runs the same decisions and writes nothing. A request without `preview` is refused with 400 `preview`, so that a forgotten parameter never writes. The browser keeps the file and sends it again for the import.
4. **Write** in one transaction, all or nothing. It locks the table `LibraryBooks` like a merge, so reading goes on while writers wait, and decides again under the lock. The answer of the import counts, not the preview. Books are written in batches, not one by one.
5. **Admin log:** one entry `library_imported` with the numbers and the ids of the created books, authors and publishers, so that an import can be taken back by hand.

Result: number of added books, authors and publishers, titles of the added books, dropped books with title, reason (`isbnExists`, `sameBook`, `twiceInFile`, `invalid`) and, where there is one, a link to the existing book. The added books are listed by title only.

## Page

Tab "Übertragen" on `/edit/library`, shown to admins only; the address answers others like the page does today. Two cards, export and import. The import goes file, preview, result, in the same card; the button names the number ("4 Bücher importieren"). Lists show 50 entries and then "Weitere anzeigen".
