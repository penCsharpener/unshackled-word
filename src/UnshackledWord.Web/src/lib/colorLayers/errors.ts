import i18n from "@/i18n";
import { ApiError, rateLimitMessage } from "@/lib/api";

/** The English refusals of the colour endpoints a user can run into. */
const MESSAGES = {
  "These words have no counterpart in the original text.": "noCounterpart",
  "A selected position is no word of this chapter at this level.": "unknownWord",
  "Every verse needs positions.": "positions",
  "A style needs at least one mark.": "noMark",
  "quotesDouble needs a colour in quotes.": "quotes",
  "Chapter does not exist in this book.": "chapter",
} as const;

/** The refusal in the language of the reader; anything unknown gives `fallback`, never the English text. */
export function colorErrorMessage(error: unknown, fallback: string): string {
  if (!(error instanceof ApiError)) return fallback;
  if (error.status === 429) return rateLimitMessage(error);
  const known = Object.entries(MESSAGES).find(([text]) => error.body?.includes(text));
  return known ? i18n.t(`bible.colorTags.errors.${known[1]}`) : fallback;
}
