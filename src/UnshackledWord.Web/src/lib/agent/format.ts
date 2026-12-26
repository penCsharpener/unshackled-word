import type { TFunction } from "i18next";
import type { AgentRun } from "./types";

/** Splits a BBCCCVVV verse id (e.g. 41001008 = Mark 1:8). */
export function decodeRefId(refId: number): { book: number; chapter: number; verse: number } {
  return {
    book: Math.floor(refId / 1_000_000),
    chapter: Math.floor(refId / 1000) % 1000,
    verse: refId % 1000,
  };
}

/** `Markus 1,1` / `Markus 1,1–8` / `Markus 1,1 – 2,5` for the verses of a run (German comma, like the reader). */
export function formatRunRange(run: Pick<AgentRun, "fromRefId" | "toRefId">, book: string): string {
  const from = decodeRefId(run.fromRefId);
  const to = decodeRefId(run.toRefId);
  const start = `${book} ${from.chapter},${from.verse}`;
  if (run.fromRefId === run.toRefId) return start;
  if (from.chapter === to.chapter) return `${start}–${to.verse}`;
  return `${start} – ${to.chapter},${to.verse}`;
}

export const formatTokens = (tokens: number, language: string): string =>
  new Intl.NumberFormat(language).format(tokens);

/** USD with cents precision, or four decimals below one cent (cheap local models). */
export function formatCost(usd: number, language: string): string {
  const digits = usd > 0 && usd < 0.01 ? 4 : 2;
  return new Intl.NumberFormat(language, {
    style: "currency",
    currency: "USD",
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
  }).format(usd);
}

/**
 * Verses a lemma run skipped because they had no work, read from the run's status note
 * (`AgentRunExecutor.SkippedNote`: "… 12 verse(s) without work skipped."); 0 when the note does not say.
 */
export function skippedVersesFromNote(note: string | undefined): number {
  const match = note?.match(/(\d+) verse\(s\) without work skipped/);
  return match ? Number(match[1]) : 0;
}

/**
 * Key line of a run (roadmap 0032.5f): "Betreiberschlüssel" for an operator run, "Schlüssel: {name}" when the key owner
 * (the last resumer) is not the creator; null otherwise.
 */
export function runKeyLabel(
  run: Pick<AgentRun, "keySource" | "keyUserId" | "keyUserName" | "createdByUserId">,
  t: TFunction,
): string | null {
  if (run.keySource === "operator") return t("agent.key.operatorRun");
  if (run.keyUserId == null || run.keyUserId === run.createdByUserId) return null;
  return t("agent.key.owner", {
    name: run.keyUserName ?? t("agent.key.ownerUser", { id: run.keyUserId }),
  });
}

/** Scope of a non-verse run (`grc`, `grc/verb`, `forms:grc/verb`, `course:12`, `speakers:40`); "–" when the mode stores none. */
export function formatRunScope(
  scope: string | undefined,
  t: TFunction,
  book: (id: number) => string = (id) => `#${id}`,
): string {
  if (!scope) return "–";
  if (scope === "speakers" || scope.startsWith("speakers:")) {
    const id = Number(scope.slice(9));
    return `${t("agent.runs.scopeSpeakers")} · ${id ? book(id) : t("agent.runs.scopeAllBooks")}`;
  }
  if (scope.startsWith("course:")) return t("agent.runs.scopeCourse", { id: scope.slice(7) });
  if (scope.startsWith("forms:")) {
    return `${t("agent.runs.scopeForms")} · ${formatRunScope(scope.slice(6), t)}`;
  }
  const [language, partOfSpeech] = scope.split("/");
  const lang = t(`formGlosses.run.languages.${language}`, { defaultValue: language });
  return partOfSpeech
    ? `${lang} · ${t(`bible.grammar.partOfSpeech.${partOfSpeech}`, { defaultValue: partOfSpeech })}`
    : lang;
}

/** Non-verse modes keep other data in the book and ref columns, so their verse range is meaningless. */
export const isVerseMode = (mode: string): boolean =>
  ["redo", "fill-open", "lemma", "lxx-tag"].includes(mode);
