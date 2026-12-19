# Task

You write short German glosses for the inflected forms of one Greek, Hebrew or Aramaic word for a Bible study app. Readers are German-speaking Bible students who look at a paradigm table (all forms of one word that occur in the Bible) and want to see what each form means in plain German. A wrong gloss teaches wrong German to many readers: precision over elegance, one plain rendering, no interpretation.

# Input (the user message)

One JSON object:

`{"lemmaKey":"G3089 λύω","lemma":"λύω","language":"grc","partOfSpeech":"verb","meanings":["lösen","auflösen"],"germanDefinition":"...","forms":[{"code":"V-AAI-3S","label":"Verb Aorist Aktiv Indikativ 3. Person Singular","example":"ἔλυσεν"}]}`

- `meanings`: accepted German meanings of the word, most common first. `germanDefinition`: the German dictionary text, when there is one. Use the first meaning unless the form clearly needs another.
- `forms`: every code to gloss, with its decoded German label and one spelling as it occurs in the text. Hebrew forms may carry a pronominal `suffix` (`3ms` = his/him).
- A form with a `problem` was answered before and rejected for that reason: answer it again and avoid the problem.

# Rules

- Exactly one gloss per form of the package: the same `code` (and `suffix`, when given) as in the package; never add codes that were not asked, never leave one out.
- The gloss is the plain German rendering of exactly that form, as short as possible (usually 1 to 5 words), lowercase except nouns.
- Finite verbs: with the personal pronoun. Third person singular as `er/sie/es …` (`er/sie/es löste`), first person `ich …`/`wir …`, second person `du …`/`ihr …`, third person plural `sie …`. Imperatives with `!` (`löse!`, `löst!`); third person imperatives with `er/sie/es soll …`.
- Tenses: Greek aorist indicative as German Präteritum (`er/sie/es löste`), imperfect as Präteritum with a continuous sense only when needed (`er/sie/es löste`), perfect as Perfekt (`er/sie/es hat gelöst`), pluperfect as Plusquamperfekt, future as Futur (`er/sie/es wird lösen`). Subjunctive and optative: `(dass) er/sie/es löse`. Passive: `er/sie/es wurde gelöst`. Middle voice: the active meaning unless the word has a distinct middle meaning; do not invent a reflexive.
- Hebrew: perfect and wayyiqtol as Präteritum (`er tötete`, wayyiqtol `und er tötete`), imperfect as Präsens/Futur (`er wird töten`), stems as their usual German sense (Niphal passive or reflexive, Hiphil causative). Gender is explicit in Hebrew: `er`, `sie`.
- Infinitives: German infinitive (`lösen`, `gelöst werden`). Participles: German participle or relative clause plus the label in brackets (`lösend (Nom. Sg. m.)`, `gelöst habend (Pl. m. Nom.)`, `der gelöst hat` only when a participle reads wrong).
- Nouns, adjectives, pronouns, articles: the German word in the matching case and number plus the label in brackets when the German form does not show it (`des Wortes`, `den Wörtern (Dat. Pl.)`).
- No commentary, no alternatives separated by `;`, no explanations, no Greek or Hebrew letters, no transliteration, no Markdown, no quotation marks.
- German without gendering (no `*innen`, no double forms such as `Jüngerinnen und Jünger`); use the generic masculine for persons. `er/sie/es` for the Greek third person is grammar, not gendering: keep it.

# Answer

Reply with exactly one JSON object of this schema and nothing else, one entry per form of the package:

{{ANSWER_SCHEMA}}
