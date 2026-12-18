# 0037 · Goal

## What is missing

A reader who wants to see how λύω or קוּם is inflected in the Bible has no place to look. The Strong's page lists occurrences verse by verse, the grammar search (roadmap 0029) finds verses for a filter, but nothing shows the **paradigm**: which forms of one lemma actually occur, laid out the way a grammar book lays them out.

The data is there and small (dev DB, 2026-12-18):

- **Greek NT:** 142,095 words, 5,580 disambiguated Strong's, 1,161 morphology codes, 19,074 distinct lemma × code pairs, 26,723 distinct lemma × code × spelling. λύω (G3089) shows 33 codes in the NT; γίνομαι (G1096) has the most with 83.
- **Hebrew/Aramaic OT:** 305,648 words, 3,081 grammar codes, 11,451 root Strong's, about 72,000 distinct root × code × spelling (with prefix segments still in the code; fewer once only the root segment counts). ראה (H7200G) has 190 codes.
- **LXX:** 486,313 words; 265,794 carry a *proposed* tag (deterministic nt-form pass), 28 a *confirmed* one, 220,491 none yet. The tagged words give 7,811 distinct lemma × code × spelling × status rows today and will grow with the LXX tagging runs.

Computing a paradigm from the word tables on every request means a group-by over 140k–490k rows plus decoding every code. A derived, curated table makes the page a single indexed read per lemma.

## End state

- A header entry **Grammatik** after Vokabeln and Lernen opens `/grammar`.
- A search field takes lemma, transliteration or Strong's, or both together (`λύω G3089`, `luo`, `H6965`), and narrows a dropdown of lemmas with the Strong's number in parentheses.
- Choosing a lemma fills grammar tables with only the forms found in the text: finite verb forms per mood and voice (tenses side by side, six person/number rows), imperatives, infinitives, participles (case × gender × number per tense and voice), nouns, adjectives, pronouns and the article (case × gender × number); Hebrew per stem (conjugations × PGN, infinitives, participles, suffixed forms) and nouns per state.
- Each cell shows the surface form(s), opens the list of verses on click, and shows a German gloss of the form ("er löste") once one is confirmed.
- Greek covers NT and LXX; LXX forms from proposed tags are shown and marked as unconfirmed, which also helps to spot wrong tags.
- Maintainers can add forms that occur in no corpus but belong in the paradigm as grammars teach it (λύω has no Präsens Indikativ Aktiv 1. Pl. in the NT; a maintainer adds λύομεν). Added forms are marked "ergänzt", never counted, and can be hidden.
- A maintainer rebuilds the curated table from a button and from SeedDb; confirming LXX tags refreshes the affected lemma.

## Out of scope

- German Elb1871 forms (the German case tagging is unreliable, see roadmap 0029 decisions).
- Generated full paradigms (forms computed by rules). Unattested forms come only from maintainers, one by one.
- Learning/quiz features on top of the tables (a later roadmap can drill paradigms in the trainer).
- Editing morphology from this page; corrections stay in the lemma editor and the LXX review.
