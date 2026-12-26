import { useTranslation } from "react-i18next";
import { Select } from "@/components/Select";
import { useAgentRuns } from "@/lib/agent/queries";
import { bookName } from "@/lib/bible/books";
import type { BibleStructureBook } from "@/lib/bible/types";
import { formatStamp } from "@/lib/format";
import {
  SPEAKER_CONFIDENCES,
  SPEAKER_REVIEW_STATES,
  SPEAKER_RUN_MODE,
  type SpeakerProposalFilter,
} from "@/lib/speakerAi/api";

export interface SpeakerAiFiltersProps {
  filter: SpeakerProposalFilter;
  books: readonly BibleStructureBook[] | undefined;
  /** URL parameter and its new value; empty removes it. */
  onChange: (key: "state" | "book" | "run" | "confidence", value: string) => void;
}

/** Filters of the AI answers. Reads the runs itself, so their polling renders only these fields. */
export function SpeakerAiFilters({ filter, books, onChange }: SpeakerAiFiltersProps) {
  const { t, i18n } = useTranslation();
  const runs = useAgentRuns().data?.filter((r) => r.mode === SPEAKER_RUN_MODE) ?? [];
  const runOptions = runs.map((r) => ({
    value: String(r.id),
    label: `#${r.id} · ${r.model} · ${formatStamp(r.createdAt, i18n.language)}`,
  }));
  // a run of the URL that is not (or not yet) in the list stays selected
  if (filter.runId && !runs.some((r) => r.id === filter.runId)) {
    runOptions.push({ value: String(filter.runId), label: `#${filter.runId}` });
  }

  return (
    <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap sm:gap-x-4">
      <Select
        label={t("speakerReview.ai.list.status")}
        value={filter.state}
        options={SPEAKER_REVIEW_STATES.map((value) => ({
          value,
          label: t(`speakerReview.ai.list.states.${value}`),
        }))}
        onChange={(value) => onChange("state", value === "pending" ? "" : value)}
      />
      <Select
        label={t("speakerReview.book")}
        value={String(filter.bibleBookId ?? "")}
        options={[
          { value: "", label: t("speakerReview.allBooks") },
          ...(books ?? []).map((b) => ({
            value: String(b.id),
            label: bookName(b, i18n.language),
          })),
        ]}
        onChange={(value) => onChange("book", value)}
      />
      <Select
        label={t("speakerReview.ai.list.run")}
        value={String(filter.runId ?? "")}
        options={[{ value: "", label: t("speakerReview.ai.list.allRuns") }, ...runOptions]}
        onChange={(value) => onChange("run", value)}
      />
      <Select
        label={t("speakerReview.ai.list.confidence")}
        value={filter.confidence ?? ""}
        options={[
          { value: "", label: t("speakerReview.ai.list.all") },
          ...SPEAKER_CONFIDENCES.map((value) => ({
            value,
            label: t(`speakerReview.ai.confidence.${value}`),
          })),
        ]}
        onChange={(value) => onChange("confidence", value)}
      />
    </div>
  );
}
