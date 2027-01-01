/** Short local date and time of an ISO timestamp. */
export const formatStamp = (iso: string, language: string): string =>
  new Intl.DateTimeFormat(language, { dateStyle: "short", timeStyle: "short" }).format(
    new Date(iso),
  );

/** A percentage from 0 to 100 in the notation of the language, rounded down to one decimal so that only all is 100 %. */
export const formatPercent = (percent: number, language: string): string =>
  new Intl.NumberFormat(language, { style: "percent", maximumFractionDigits: 1 }).format(
    // the tiny addend keeps 61.3 from becoming 61.2 through its binary fraction
    Math.floor(percent * 10 + 1e-9) / 1000,
  );

/** Local date of an ISO timestamp. */
export const formatDate = (iso: string, language: string): string =>
  new Intl.DateTimeFormat(language, { dateStyle: "medium" }).format(new Date(iso));
