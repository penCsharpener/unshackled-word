import type {
  ChapterWord,
  GetWordDetailResponse,
  HighlightKind,
  RevisedVerse,
  VerseWords,
  WordToken,
} from "./types";

/** A Hebrew word ending in a maqaf is written together with the following word, without a space. */
export const separatorAfter = (original: string): "" | " " =>
  original.trimEnd().endsWith("\u05BE") ? "" : " ";

/** The word without the punctuation around it ("Welt," → "Welt"), for places outside the running text. */
export const withoutPunctuation = (text: string): string =>
  text.replace(/^[^\p{L}\p{N}]+|[^\p{L}\p{N}\p{M}]+$/gu, "") || text;

/** Letters and combining marks only, so "λόγος," and "λόγος" count as the same form. */
const NON_LETTERS = /[^\p{L}\p{M}]/gu;

const normalizeForm = (word: ChapterWord): string =>
  (word.original ?? "").replace(NON_LETTERS, "").normalize("NFC").toLowerCase();

/** React key / lookup key of a word: `r<revisionWordId>` for revision words, else `b<id>` (revision words may have id 0). */
export const wordKey = (word: Pick<WordToken, "id" | "revisionWordId">): string =>
  word.revisionWordId !== undefined ? `r${word.revisionWordId}` : `b${word.id}`;

/**
 * Groups API rows into verses of words. The API returns one row per original-language reading, so
 * rows with the same word id are merged into one token with several senses. A sense's key is the
 * Strong's number, falling back to the lemma (the Old Testament has no lemma, the New Testament both).
 */
export function groupWordsByVerse(
  words: ChapterWord[],
  revisedVerses: RevisedVerse[] = [],
): VerseWords[] {
  const tokens = new Map<string, { verse: number; position: number; token: WordToken }>();
  for (const row of words) {
    const rowKey = wordKey(row);
    let entry = tokens.get(rowKey);
    if (!entry) {
      entry = {
        verse: row.verse,
        position: row.positionInVerse,
        token: {
          id: row.id,
          text: row.wordInContext,
          senses: [],
          position: row.positionInVerse,
          ...(row.revisionWordId !== undefined && { revisionWordId: row.revisionWordId }),
          ...((row.revisionWordId === undefined || row.basePositionInVerse !== undefined) && {
            basePosition:
              row.revisionWordId === undefined ? row.positionInVerse : row.basePositionInVerse,
          }),
        },
      };
      tokens.set(rowKey, entry);
    }
    const key = row.strongs ?? row.lemma;
    if (!key) continue;
    const form = normalizeForm(row);
    if (!entry.token.senses.some((s) => s.key === key && s.form === form)) {
      entry.token.senses.push({ key, form });
    }
  }

  const verses = new Map<number, { position: number; token: WordToken }[]>();
  for (const { verse, position, token } of tokens.values()) {
    const list = verses.get(verse) ?? [];
    list.push({ position, token });
    verses.set(verse, list);
  }
  const revisedByVerse = new Map(revisedVerses.map((r) => [r.verse, r]));
  return [...verses.entries()]
    .sort(([a], [b]) => a - b)
    .map(([verse, list]) => ({
      verse,
      words: list.sort((a, b) => a.position - b.position).map((e) => e.token),
      ...(revisedByVerse.has(verse) && { revised: revisedByVerse.get(verse) }),
    }));
}

/**
 * Which words to highlight while `hovered` is active: every word sharing a key with it. A shared key
 * with an identical original form is `same`, otherwise `related`. The hovered word itself is `same`.
 */
export function buildHighlights(
  hovered: WordToken | undefined,
  verses: readonly VerseWords[],
): Map<string, HighlightKind> {
  const result = new Map<string, HighlightKind>();
  if (!hovered || hovered.senses.length === 0) return result;

  for (const { words } of verses) {
    for (const word of words) {
      let kind: HighlightKind | undefined;
      for (const sense of word.senses) {
        for (const own of hovered.senses) {
          if (own.key !== sense.key) continue;
          if (own.form !== "" && own.form === sense.form) kind = "same";
          else kind ??= "related";
        }
      }
      if (wordKey(word) === wordKey(hovered)) kind = "same";
      if (kind) result.set(wordKey(word), kind);
    }
  }
  return result;
}

/** Ids of the German words translated together with the open word (its phrase), including the word itself. */
export function phraseWordIds(detail: GetWordDetailResponse | undefined): Set<number> {
  const ids = new Set<number>();
  if (!detail?.coMappedWords?.length) return ids;
  ids.add(detail.wordId);
  for (const word of detail.coMappedWords) ids.add(word.wordId);
  return ids;
}
