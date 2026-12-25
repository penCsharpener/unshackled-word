/**
 * German hyphenation for the book view: Liang's algorithm with the TeX patterns "hyph-de-1996" (MIT, the notice stands in
 * the file, which is kept as published: https://github.com/hyphenation/tex-hyphen). Loaded together with the book font.
 */

/** Letters that stay on either side of a hyphen, as the patterns ask for. */
const MIN_LETTERS = 2;
/** Shorter words stay whole: "Er-de" disturbs more than a wide gap. */
const MIN_WORD = 6;

/** Where a word may be broken: indexes into its text, ascending. */
export type Hyphenate = (word: string) => readonly number[];

/** "zz2w": the letters "zzw" with the values 0 0 2 0 before, between and after them. */
function readPattern(pattern: string): [string, number[]] {
  let letters = "";
  const values = [0];
  for (const char of pattern) {
    if (char >= "0" && char <= "9") values[letters.length] = Number(char);
    else {
      letters += char;
      values.push(0);
    }
  }
  return [letters, values];
}

export function createHyphenator(tex: string): Hyphenate {
  const body = /\\patterns\{([^}]*)\}/.exec(tex)?.[1];
  if (!body) throw new Error("hyphenation patterns missing");
  const patterns = new Map(body.replace(/%.*/g, "").split(/\s+/).filter(Boolean).map(readPattern));
  const longest = Math.max(...[...patterns.keys()].map((letters) => letters.length));

  const breaksOf = (letters: string): number[] => {
    if (letters.length < MIN_WORD) return [];
    const text = `.${letters.toLowerCase()}.`;
    // a letter that changes its length in lower case would shift every index
    if (text.length !== letters.length + 2) return [];
    const values: number[] = new Array(text.length + 1).fill(0);
    for (let from = 0; from < text.length; from++) {
      for (let to = from + 1; to <= Math.min(text.length, from + longest); to++) {
        patterns.get(text.slice(from, to))?.forEach((value, i) => {
          values[from + i] = Math.max(values[from + i] as number, value);
        });
      }
    }
    const found: number[] = [];
    for (let at = MIN_LETTERS; at <= letters.length - MIN_LETTERS; at++) {
      if ((values[at + 1] as number) % 2 === 1) found.push(at);
    }
    return found;
  };

  const known = new Map<string, readonly number[]>();
  return (word) => {
    let found = known.get(word);
    if (!found) {
      const all: number[] = [];
      for (const run of word.matchAll(/\p{L}+/gu)) {
        // a hyphen the word already has: "Beth-El"
        if (run.index > MIN_LETTERS && word[run.index - 1] === "-") all.push(run.index);
        for (const at of breaksOf(run[0])) all.push(run.index + at);
      }
      found = all;
      known.set(word, found);
    }
    return found;
  };
}

let hyphenate: Hyphenate | undefined;

export async function loadHyphenation(): Promise<void> {
  if (hyphenate) return;
  const { default: tex } = await import("@/assets/hyphenation/hyph-de-1996.tex?raw");
  hyphenate = createHyphenator(tex);
}

/** Only valid after `loadBookFont()` resolved. */
export const hyphenateGerman: Hyphenate = (word) => {
  if (!hyphenate) throw new Error("hyphenation not loaded");
  return hyphenate(word);
};
