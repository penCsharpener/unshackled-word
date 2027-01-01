import type { TFunction } from "i18next";
import type { BookNote } from "./api";

/** "S. 34, Z. 12 bis S. 36" or "Zum ganzen Buch"; the download of the server follows the same rules. */
export function noteReference(
  t: TFunction,
  { fromPage, toPage, line }: Pick<BookNote, "fromPage" | "toPage" | "line">,
): string {
  if (fromPage === undefined) return t("bookNotes.reference.book");
  const values = { from: fromPage, to: toPage, line };
  if (toPage === undefined) {
    return t(`bookNotes.reference.${line === undefined ? "page" : "line"}`, values);
  }
  return t(`bookNotes.reference.${line === undefined ? "range" : "lineRange"}`, values);
}
