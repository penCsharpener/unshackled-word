# 0044 · Editor

Here a user builds a colour code of their own. **The app brings none:** no layer, no style, no rule, no suggestion which word gets which colour. All names and colours below are examples of what a user may enter.

German texts are proposed wording; every text exists in both languages. New components are proposed in chat before they are built and entered in `Components.md`.

## Pages

| Route | Content |
|---|---|
| `/color-layers` | All layers with author, styles as samples and number of tags; "Aktivieren"; own ones first, with "Bearbeiten"; "Neue Ebene". Without any layer an `EmptyState`: "Noch keine Farbebenen. Lege deine eigene an." |
| `/color-layers/:id` | One layer in `Tabs`: "Stile", "Regeln", "Markierungen". The creator edits; for everybody else, maintainers too, the same page without controls. |

A **new layer** needs a name and the CC0 confirmation: "Die Ebene ist für alle sichtbar und gemeinfrei (CC0)." It starts empty, and the page opens at "Stile". Name and description can be changed, the layer deleted after a confirmation that names the number of styles, rules and tags.

An imported layer says "Importiert, nicht bearbeitbar". Maintainers have "In den Seed aufnehmen" and "Ausblenden" here.

## Styles

A list in the order of the legend. Creating and changing happen in the same form:

- **Meaning:** free text, required, shown in the legend. The field has no suggestions.
- **Marks:** one row per kind (background, brackets, quotation marks single or double, underline, dotted underline, box, circle, margin line) with a `Switch` and the ten colours as buttons with names; bold and italic with a `Switch`. Any combination, at least one.
- **Live sample:** a neutral text over three lines, so that line breaks show, drawn by the same code as the reader. In German, Greek and Hebrew.
- **Notice** if another style of the layer looks the same, or differs in colour only: such pairs are hard to tell apart without full colour vision. It does not block saving.

Order by moving up and down. **Deleting** a style that is not used is immediate with "Rückgängig"; a used one asks: move its rules and tags to another style, or delete them too, with their numbers.

## Rules

A rule colours all occurrences of what it names (bulk tag, [04](04-model.md#bulk-tags)). The form:

1. **What:** any number of Strong's numbers (`StrongsKeyPicker`), and any of the word classes "Personennamen", "Ortsnamen", "Völkernamen", "Grundzahlen", "Ordnungszahlen". A class is only a target; it has no colour until the user gives it one.
2. **Except:** Strong's numbers that are not coloured, such as "ein" (`G1520`, `H0259`) among the cardinals.
3. **Style:** one of the layer, or "Neuer Stil …".
4. **What it hits**, before saving and at every change (after a pause in typing):
   - number of source words and German words, per Testament and per Strong's number;
   - the occurrences, paged and filtered by book, as verses with the hit words in the chosen style;
   - a notice if one Testament has no hit. A Greek number never colours the Old Testament. The counterpart cannot be suggested: `StrongsGreekHebrewLinks` has only 197 pairs.

**Leaving out occurrences:** every hit has a `Switch`. Off stores an exception. The filter "Ausgenommen" lists them, and switching on brings one back. For an unsaved rule the choice is kept in the form and saved with it.

The list of rules shows for each: targets, style as a sample, hits, exceptions. Order by moving, because it decides between two rules ([04](04-model.md#precedence)). Deleting a rule removes its exceptions and offers "Rückgängig".

The same form opens as a dialog "Alle Vorkommen färben" from the Strong's page and the word detail, with the number filled in and a choice among the own layers.

## Tags

The tags made in the reader, by book: reference, German words in their style, link to the place, change style, remove. Also the number of tags and exceptions that no longer match the text, with a list.

## Rendering

- The draft of a form stays in the form. Typing or choosing a colour renders the form and its sample, not the lists.
- Rows of styles, rules, hits and tags are memoised with stable functions. Switching one hit renders one row; render-count test.
