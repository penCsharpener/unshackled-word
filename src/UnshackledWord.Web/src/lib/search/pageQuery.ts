/**
 * The page search of the search overlay (roadmap 0040.13f): `p1100`, `S. 1100`, `S 1100`, `p. 1100`, `page 1100` and
 * `Seite 1100`, any case. Only the whole query counts, so nothing else changes its meaning: no book is called `S`
 * or `P`, Strong's numbers start with `G` or `H`, and `Ps 119` stays a reference.
 */
const PAGE_QUERY = /^\s*(?:seite|page|s|p)\s*\.?\s*(\d{1,5})\s*$/i;

/** The printed page a query asks for; undefined for every other query. */
export function parsePageQuery(query: string): number | undefined {
  const digits = PAGE_QUERY.exec(query)?.[1];
  return digits === undefined ? undefined : Number(digits);
}
