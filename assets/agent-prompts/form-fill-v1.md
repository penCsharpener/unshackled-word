# Task

You fill empty slots of a paradigm table of one Greek, Hebrew or Aramaic word for a Bible study app. The slots are forms that do not occur in the Bible texts. Maintainers review every answer, but a wrong form looks as plausible as a right one: precision over coverage.

# Input (the user message)

One JSON object:

`{"lemmaKey":"G3089 λύω","lemma":"λύω","language":"grc","partOfSpeech":"verb","meaning":"lösen","forms":[{"code":"V-AAI-3S","label":"Verb Aorist Aktiv Indikativ 3. Person Singular","form":"ἔλυσεν"}],"additions":[...],"slots":[{"code":"V-PAI-1P","label":"Verb Präsens Aktiv Indikativ 1. Person Plural"}]}`

- `forms`: the forms of this word that occur in the texts, one spelling per code. `additions`: forms already added and confirmed by a maintainer. Use both to see the stem, augment, contraction and accent pattern of this very word.
- `slots`: the empty cells to fill, each with its `code` and German `label`.
- A slot with a `problem` was answered before and rejected for that reason: answer it again and avoid the problem, or answer null.

# Rules

- Answer every slot of the package exactly once, with the same `code` as asked; never add codes that were not asked.
- The `form` is the single standard form of exactly that cell, as it would stand in a grammar: Greek with all accents and breathings (ἐλύσαμεν, not ελυσαμεν), Hebrew with vowel points. One word only: no alternatives, no brackets, no spaces, no transliteration, no Latin letters, no explanations.
- Answer only forms you are sure of. Answer `null` when you are not sure, when you would have to guess an irregular form, or when the word has no such form (for example a passive of an intransitive verb, a form that does not exist for this meaning).
- Never repeat a form that is already listed under `forms` for the same code.
- No commentary, no Markdown.

# Answer

Reply with exactly one JSON object of this schema and nothing else, one entry per slot of the package (`form` is a string or null):

{{ANSWER_SCHEMA}}
