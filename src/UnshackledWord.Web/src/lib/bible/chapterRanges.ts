/**
 * A set of chapters as text, like `PrintChapterRanges` on the server: ranges of `book * 1000 + chapter` separated by
 * spaces ("19001-19150 20010-20029"), sorted and merged.
 */
export const chapterId = (bookId: number, chapter: number) => bookId * 1000 + chapter;

const RANGE = /^([1-9]\d{3,4})(?:-([1-9]\d{3,4}))?$/;

export function rangesOf(text: string): [first: number, last: number][] {
  return text.split(" ").flatMap((part) => {
    const match = RANGE.exec(part);
    if (!match) return [];
    const first = Number(match[1]);
    return [[first, Number(match[2] ?? first)]];
  });
}

export function chaptersOf(text: string): Set<number> {
  const chapters = new Set<number>();
  for (const [first, last] of rangesOf(text)) {
    for (let id = first; id <= last; id++) chapters.add(id);
  }
  return chapters;
}

export function rangesText(chapters: Iterable<number>): string {
  const ranges: [number, number][] = [];
  for (const id of [...new Set(chapters)].sort((a, b) => a - b)) {
    const last = ranges[ranges.length - 1];
    if (last && last[1] === id - 1) last[1] = id;
    else ranges.push([id, id]);
  }
  return ranges.map(([a, b]) => (a === b ? String(a) : `${a}-${b}`)).join(" ");
}

export function withChapter(text: string, id: number, on: boolean): string {
  const chapters = chaptersOf(text);
  if (on) chapters.add(id);
  else chapters.delete(id);
  return rangesText(chapters);
}
