# 0037 · Paradigm layouts

`ParadigmLayoutBuilder` (Application/Features/GrammarForms) turns a group's rows into sections. A table appears only when at least one form fills it, and a column (tense, conjugation) only when it has a form. Rows always list every possible slot (all six persons, all five cases, all ten PGN), empty ones show "–", so the shape of the paradigm stays recognisable; the view option "leere Zeilen ausblenden" drops them (the server sends all rows, the frontend filters). The order is fixed per layout, not by frequency. Tables that stand next to each other in one section share their row heights per row label, so "Gen." or "3. m. Sg." sits at the same eye level across the line; a table on the next line starts fresh. Labels are i18n keys (`grammar.*` as in 0029, plus `paradigm.*`).

## Greek

| Section | One table per | Rows | Columns |
|---|---|---|---|
| Finite verb forms | mood (Indikativ, Konjunktiv, Optativ) × voice | 1sg 2sg 3sg 1pl 2pl 3pl | tenses found: Präsens, Imperfekt, Futur, Aorist, Perfekt, Plusquamperfekt |
| Imperative | voice | 2sg 3sg 2pl 3pl | tenses found |
| Infinitives | — (one table) | Aktiv, Medium, Passiv | tenses found |
| Participles | tense × voice | Nom Gen Dat Akk Vok | Sg m f n · Pl m f n |
| Nouns | — | Nom Gen Dat Akk Vok | Sg · Pl |
| Adjectives, article, pronouns (3 genders) | degree (Positiv/Komparativ/Superlativ; article and pronouns have one) | Nom … Vok | Sg m f n · Pl m f n |
| Personal pronouns | person | Nom … Vok | Sg · Pl |
| Indeclinable (adverb, particle, conjunction, preposition, Hebrew loanword) | — | one row per form | — |

The "je Tempus" view splits a finite table into one table per tense (rows 1sg…3pl, one column), as in the request ("Präsens Indikativ Aktiv", then "Aorist Indikativ Aktiv"). It is the default below `md`.

## Hebrew / Aramaic

| Section | One table per | Rows | Columns |
|---|---|---|---|
| Finite verb forms | stem (Qal, Nif'al, Pi'el, Pu'al, Hif'il, Hof'al, Hitpa'el, rarer stems as found) | 3ms 3fs 2ms 2fs 1cs · 3mp 3fp 2mp 2fp 1cp | Perfekt, Imperfekt, Wayyiqtol, Weqatal, Kohortativ, Jussiv, Imperativ (found only) |
| Infinitives | stem | constructus, absolutus | — |
| Participles | stem | aktiv, passiv | ms fs mp fp (state as a marker on the form) |
| Suffixed verb forms | stem | suffix 1cs … 3fp | conjugation of the host form |
| Nouns, adjectives | — | absolut, constructus, determiniert | Sg · Pl · Dual (gender in the title when it varies) |
| Suffixed nominal forms | — | suffix 1cs … 3fp | Sg · Pl |
| Particles, prepositions | — | one row per form | — |

Aramaic stems (Peal, Pael, Haphel, …) use the same layout with the decoder's stem labels.

## Cell

A cell holds one or more forms (`FormKey` groups), ordered: NT/OT confirmed, LXX confirmed, LXX proposed. Each form shows:

- the spelling (most frequent), the count as a small number, corpus marker `LXX` for LXX-only forms;
- **proposed** LXX forms in grey italics (`--uw-fg-muted`) with the `LXX` marker and the tip "LXX, Tag nur vorgeschlagen (n Stellen)"; no extra border, the grey carries the meaning together with the marker and the tip, never colour alone;
- **added** forms (maintainer, not attested) with the marker `ergänzt`, no count, tip "Nicht im Bibeltext belegt – von einem Maintainer ergänzt"; they sort last in a cell and fill a row for "leere Zeilen ausblenden" like any form;
- the German gloss below in muted text when confirmed (maintainers also see proposals, marked "KI");
- click → verse list (side panel on wide screens, full-width sheet below `md`); for an added form the panel shows "nicht belegt", the source, who added it and when, and for maintainers "Bearbeiten" / "Entfernen".

Maintainer view: every empty cell holds a faint "+" (the cell's code fixed in the add dialog), and every section ends with "+ Form ergänzen" (any code, also for a tense or stem without a column yet). The dialog asks for form, code (with its decoded German label), source/note and an optional German gloss, and refuses forms that are attested or already added.

Above the tables: corpus switch (NT/AT · LXX · beide; LXX only for Greek), the variant chips (`H6965B erheben · H6965I aufrichten …`), "nur vorgeschlagene LXX-Formen" as a maintainer filter, the "kompakt / je Tempus" toggle, and three display switches: "leere Zeilen ausblenden" (default off), "Deutsch" (gloss lines on/off, default on; the verse panel always shows the gloss) and "ergänzte Formen" (default on). The switches are kept in `localStorage`. Added forms show under every corpus choice, since they belong to none.

## Datenzeilen

The last block of the page (also in the table of contents) is "Datenzeilen": a switch "Datenzeilen zeigen (n)", off by default, that opens the `LemmaForms` rows of the lemma as a plain table (Strong's, Textbasis — NT, AT, LXX or "ergänzt" —, Status, Code, Gruppe, the decoded keys with German labels, Schreibung, Schlüssel, Stellen, Deutsch). The same filters as above apply (corpus, variant, maintainer filter); proposed rows are grey. It shows where each table cell comes from and makes odd codes easy to spot. The rows load only when the switch is turned on; the switch state is kept in `localStorage`.
