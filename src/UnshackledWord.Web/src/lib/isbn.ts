// The same rules as `Domain/Models/Publications/Isbn.cs`, for the feedback at the field; the server decides.

export type IsbnCheck = { isbn13: string } | { error: "format" | "checkDigit" };

/** Spaces, hyphens and the dashes a copied ISBN may carry. */
export const compactIsbn = (input: string) =>
  input.replace(/[\s\-\u2010-\u2013]/g, "").toUpperCase();

function checkDigit13(digits: string): string {
  let sum = 0;
  for (let i = 0; i < 12; i++) sum += Number(digits[i]) * (i % 2 === 0 ? 1 : 3);
  return String((10 - (sum % 10)) % 10);
}

export function checkIsbn(input: string): IsbnCheck {
  const text = compactIsbn(input);
  if (text.length === 13) {
    if (!/^97[89]\d{10}$/.test(text)) return { error: "format" };
    return checkDigit13(text) === text[12] ? { isbn13: text } : { error: "checkDigit" };
  }
  if (!/^\d{9}[\dX]$/.test(text)) return { error: "format" };
  let sum = 0;
  for (let i = 0; i < 10; i++) sum += (10 - i) * (text[i] === "X" ? 10 : Number(text[i]));
  if (sum % 11 !== 0) return { error: "checkDigit" };
  const body = `978${text.slice(0, 9)}`;
  return { isbn13: body + checkDigit13(body) };
}

/** Whether an ISBN of an edition matches what was typed into the search: a part of it, or the whole ISBN-10. */
export function isbnMatches(isbns: readonly string[], query: string): boolean {
  const text = compactIsbn(query);
  if (!text) return true;
  const whole = checkIsbn(text);
  const wanted = "isbn13" in whole ? whole.isbn13 : text;
  return isbns.some((isbn) => isbn.includes(wanted));
}

/** One field of an ISBN list; `key` is stable while the value changes. */
export interface IsbnRow {
  key: number;
  value: string;
}

let rowKey = 0;
export const isbnRow = (value = ""): IsbnRow => ({ key: ++rowKey, value });
