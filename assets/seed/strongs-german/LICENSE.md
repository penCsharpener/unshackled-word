# Licence of `texts.csv` (German Strong's texts)

The rest of this repository is CC0. The file `texts.csv` in this folder is **not** CC0: it is a derived work and carries the licences of its sources.

## What the texts are

Every row is a German translation of an English source text:

- Kind `lexicon`: a translation of the STEP Bible lexicon text of a Strong's entry (STEPBible.org, Tyndale House, Cambridge). Source licence: CC BY 4.0, https://creativecommons.org/licenses/by/4.0/. Attribution: STEPBible.org, Tyndale House, https://www.STEPBible.org.
- Kinds `derivation`, `strongsDef` and `kjvDef`: a translation of a part of the Strong's Greek and Hebrew dictionaries (James Strong, 1890/1894, public domain) in the digital edition of Open Scriptures, https://github.com/openscriptures/strongs. The digital files are CC-BY-SA; the translations therefore stay under CC BY-SA (share alike) as well.

Where both apply, the stricter terms hold: attribute STEPBible.org (Tyndale House) and Open Scriptures, state that the texts were translated and changed, and share the texts under the same terms (CC BY-SA 4.0 is compatible with CC BY 4.0).

## Review state

The column `Status` tells how far a text was checked:

- `approved`: reviewed by a maintainer (column `Source`: `ai` = accepted machine translation, `human` = written or edited by a maintainer).
- `proposed`: an unreviewed machine translation. It may contain errors and must not be shown as reviewed text.

The English source texts are not part of this file; the app downloads them from the sources above.
