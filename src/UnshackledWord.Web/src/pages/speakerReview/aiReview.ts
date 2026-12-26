import type { QueryClient } from "@tanstack/react-query";
import { speakerKeys } from "@/lib/bible/speakers";
import type { Speaker } from "@/lib/bible/types";
import {
  type SpeakerDecision,
  type SpeakerDecisionResult,
  type SpeakerRunProposal,
  type SpeakerRunProposalList,
  speakerAiKeys,
} from "@/lib/speakerAi/api";

/** What a decision (or several at once) came back with. */
export interface SpeakerDecisionOutcome {
  action: SpeakerDecision["action"];
  items: readonly SpeakerRunProposal[];
  results: readonly SpeakerDecisionResult[];
}

/**
 * After a decision: the list with its counts, the chapters of the items (reader), "Offen" and the reports of their runs
 * are out of date; nothing else is.
 */
export function refreshAfterDecision(client: QueryClient, items: readonly SpeakerRunProposal[]) {
  void client.invalidateQueries({ queryKey: speakerAiKeys.proposals });
  void client.invalidateQueries({ queryKey: speakerKeys.open });
  const chapters = new Map(items.map((i) => [`${i.bibleBookId}:${i.chapter}`, i]));
  for (const { bibleBookId, chapter } of chapters.values()) {
    void client.invalidateQueries({ queryKey: ["speakers", "chapter", bibleBookId, chapter] });
  }
  for (const runId of new Set(items.flatMap((i) => (i.runId ? [i.runId] : [])))) {
    void client.invalidateQueries({ queryKey: speakerAiKeys.report(runId) });
  }
  // comparisons of other items of these chapters; a decided item has none any more
  const ids = new Set(items.map((i) => i.id));
  void client.invalidateQueries({
    queryKey: ["speakerReviewPreview", "ai"],
    predicate: (query) => !ids.has(query.queryKey[2] as number),
  });
}

const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);

/**
 * Keeps the objects of unchanged items and speakers by id across a reload. The default compares by index, so removing a
 * decided row would give every row after it a new object and render it again. Equal answers keep the old object: the
 * observer asks again on every render while it shows the previous page.
 */
export function shareById(before: unknown, after: unknown): unknown {
  if (before === undefined || before === after) return after;
  if (same(before, after)) return before;
  const old = before as SpeakerRunProposalList;
  const next = after as SpeakerRunProposalList;
  const keep = <T extends { id: number }>(from: readonly T[], list: readonly T[]) => {
    const known = new Map(from.map((e) => [e.id, e]));
    return list.map((e) => {
      const found = known.get(e.id);
      return found && same(found, e) ? found : e;
    });
  };
  return {
    ...next,
    proposals: keep(old.proposals, next.proposals),
    speakers: keep<Speaker>(old.speakers, next.speakers),
  };
}

/** The speakers one row names. */
export function speakerIdsOf(item: SpeakerRunProposal): number[] {
  const values = item.words.flatMap((w) => [w.before?.speakerId, w.after?.speakerId]);
  const ids = [...values, item.speakerId, item.finalSpeakerId, item.suggestedSpeakerId];
  return [...new Set(ids.filter((id): id is number => id !== undefined))];
}
