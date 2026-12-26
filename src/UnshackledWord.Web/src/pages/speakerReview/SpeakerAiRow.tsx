import { useMutation, useQueryClient } from "@tanstack/react-query";
import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { describeApiError } from "@/lib/api";
import type { BibleStructureBook, Speaker, SpeakerWordValue } from "@/lib/bible/types";
import { formatStamp } from "@/lib/format";
import { type SpeakerDecision, type SpeakerRunProposal, speakerAiApi } from "@/lib/speakerAi/api";
import { type SpeakerChoice, SpeakerPicker } from "../chapter/speakers/SpeakerPicker";
import { refreshAfterDecision, type SpeakerDecisionOutcome, speakerIdsOf } from "./aiReview";
import { SpeakerProposalPreview } from "./SpeakerProposalPreview";
import { firstWordOf, passageHref, passageLabel, speakerName } from "./shared";

const TONES: Record<NonNullable<SpeakerRunProposal["state"]>, StatusTone> = {
  pending: "info",
  accepted: "ok",
  changed: "ok",
  rejected: "warning",
  superseded: "neutral",
};

export interface SpeakerAiRowProps {
  item: SpeakerRunProposal;
  speakers: readonly Speaker[];
  books: readonly BibleStructureBook[] | undefined;
  /** Level of the German text of the comparison. */
  level: number;
  selected: boolean;
  /** stable */
  onSelect: (id: number, selected: boolean) => void;
  /** stable */
  onDone: (outcome: SpeakerDecisionOutcome) => void;
}

/** `item` is kept by id across reloads; of the speakers of the answer only the ones this row names count. */
function sameRow(a: SpeakerAiRowProps, b: SpeakerAiRowProps) {
  return (
    a.item === b.item &&
    a.selected === b.selected &&
    a.books === b.books &&
    a.level === b.level &&
    a.onSelect === b.onSelect &&
    a.onDone === b.onDone &&
    (a.speakers === b.speakers ||
      speakerIdsOf(b.item).every(
        (id) => a.speakers.find((s) => s.id === id) === b.speakers.find((s) => s.id === id),
      ))
  );
}

/** Speakers (or the narrator) of one side; without colours, which depend on the whole chapter (the comparison shows them). */
function Values({
  values,
  speakers,
}: {
  values: readonly (SpeakerWordValue | undefined)[];
  speakers: readonly Speaker[];
}) {
  const { t, i18n } = useTranslation();
  const named = new Map(
    values.map((v) => [
      v ? (v.speakerId ?? "open") : "narrator",
      v
        ? v.speakerId === undefined
          ? t("speakerReview.openSpeaker")
          : speakerName(speakers, v.speakerId, i18n.language)
        : t("bible.speakers.edit.narrator"),
    ]),
  );
  return [...named].map(([key, name], index) => (
    <span key={key}>
      {index > 0 && ", "}
      {name}
    </span>
  ));
}

/**
 * One answered speech (roadmap 0041.8g). Comparison, choice and requests are its own state, so that using it renders no
 * other row.
 */
export const SpeakerAiRow = memo(function SpeakerAiRow({
  item,
  speakers,
  books,
  level,
  selected,
  onSelect,
  onDone,
}: SpeakerAiRowProps) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [compare, setCompare] = useState(false);
  const [changing, setChanging] = useState(false);
  const [choice, setChoice] = useState<SpeakerChoice>();
  const decide = useMutation({
    mutationFn: (body: SpeakerDecision) => speakerAiApi.decide(body),
    onSuccess: (answer, body) => {
      refreshAfterDecision(queryClient, [item]);
      setChanging(false);
      setCompare(false);
      onDone({ action: body.action, items: [item], results: answer.results });
    },
  });
  const busy = decide.isPending;
  const pending = item.state === "pending";
  const open = item.state === undefined;

  const verses = item.words.map((w) => w.verse);
  const first = Math.min(...verses);
  const last = Math.max(...verses);
  const reference = passageLabel(books, i18n.language, item.bibleBookId, item.chapter, first, last);
  const speech = t("speakerReview.ai.list.speech", { reference, word: firstWordOf(item) });
  const editHref = passageHref(item.bibleBookId, item.chapter, first, true);
  const nameOf = (id: number) => speakerName(speakers, id, i18n.language);
  const suspected =
    item.suggestedSpeakerId === undefined ? item.name : nameOf(item.suggestedSpeakerId);
  const values = (side: "before" | "after") => (
    <Values values={item.words.map((w) => w[side])} speakers={speakers} />
  );

  return (
    <li
      data-ai-row={item.id}
      className="grid min-w-0 gap-2 rounded-md border border-border bg-surface-muted p-3 text-sm"
    >
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        {pending && !item.stale && (
          <input
            type="checkbox"
            className="size-4 accent-accent"
            aria-label={t("speakerReview.ai.list.select", { reference: speech })}
            checked={selected}
            onChange={(event) => onSelect(item.id, event.target.checked)}
          />
        )}
        <Link
          to={passageHref(item.bibleBookId, item.chapter, first)}
          data-row-link=""
          className="font-medium text-accent underline"
        >
          {reference}
        </Link>
        {item.confidence && (
          <StatusBadge tone={item.confidence === "high" ? "info" : "warning"}>
            {t(`speakerReview.ai.confidence.${item.confidence}`)}
          </StatusBadge>
        )}
        {item.state === undefined ? (
          <StatusBadge tone="neutral">
            {t(`speakerReview.ai.report.kinds.${item.kind}`)}
          </StatusBadge>
        ) : (
          !pending && (
            <StatusBadge tone={TONES[item.state]}>
              {t(`speakerReview.ai.list.state.${item.state}`)}
            </StatusBadge>
          )
        )}
        {item.runId !== undefined && (
          <span className="text-xs text-fg-muted">
            {t("speakerReview.ai.list.runOf", { id: item.runId, model: item.model })}
          </span>
        )}
      </div>
      <p dir="auto" className="break-words font-original text-lg">
        {item.words.map((w) => w.text ?? "…").join(" ")}
      </p>
      {!open && (
        <p>
          {t("speakerReview.ai.list.before")} {values("before")}
          <span aria-hidden="true"> → </span>
          <span className="sr-only">, </span>
          {t("speakerReview.ai.list.after")} {values("after")}
        </p>
      )}
      {open && suspected && <p>{t("speakerReview.ai.report.suspected", { name: suspected })}</p>}
      {item.reason && (
        <p className="break-words text-fg-muted">
          {t("speakerReview.ai.list.reason", { reason: item.reason })}
        </p>
      )}
      {item.state === "changed" && (
        <p>
          {t("speakerReview.ai.list.chosen", {
            speaker:
              item.finalSpeakerId === undefined
                ? t("bible.speakers.edit.narrator")
                : nameOf(item.finalSpeakerId),
          })}
        </p>
      )}
      {!pending && item.decidedAt && (
        <p className="text-fg-muted">
          {item.decidedByDisplayName &&
            `${t("speakerReview.decidedBy", { name: item.decidedByDisplayName })} · `}
          {formatStamp(item.decidedAt, i18n.language)}
        </p>
      )}
      {item.stale && (
        <p className="flex flex-wrap items-center gap-2">
          <StatusBadge tone="warning">{t("speakerReview.stale")}</StatusBadge>
          <span>{t("speakerReview.ai.list.staleText")}</span>
        </p>
      )}
      {pending && (
        <div className="flex flex-wrap items-center gap-2">
          {!item.stale && (
            <>
              <Button
                variant="ghost"
                size="sm"
                aria-expanded={compare}
                aria-label={t(`speakerReview.ai.list.${compare ? "hideCompareAt" : "compareAt"}`, {
                  reference: speech,
                })}
                onClick={() => setCompare(!compare)}
              >
                {t(compare ? "speakerReview.hideCompare" : "speakerReview.compare")}
              </Button>
              <Button
                variant="primary"
                size="sm"
                aria-label={t("speakerReview.acceptAt", { reference: speech })}
                disabled={busy}
                onClick={() => decide.mutate({ ids: [item.id], action: "accept" })}
              >
                {t("speakerReview.accept")}
              </Button>
              <Button
                size="sm"
                aria-expanded={changing}
                aria-label={t("speakerReview.ai.list.changeAt", { reference: speech })}
                disabled={busy}
                onClick={() => {
                  setChoice(undefined);
                  setChanging(!changing);
                }}
              >
                {t("speakerReview.ai.list.change")}
              </Button>
            </>
          )}
          <Button
            size="sm"
            aria-label={t("speakerReview.rejectAt", { reference: speech })}
            disabled={busy}
            onClick={() => decide.mutate({ ids: [item.id], action: "reject" })}
          >
            {t("speakerReview.reject")}
          </Button>
          {item.stale && (
            <Link to={editHref} className="text-accent underline">
              {t("speakerReview.ai.list.editRange")}
            </Link>
          )}
        </div>
      )}
      {open && (
        <p>
          <Link to={editHref} className="text-accent underline">
            {t("speakerReview.ai.list.assign")}
          </Link>
        </p>
      )}
      {changing && pending && !item.stale && (
        <div className="grid gap-2 rounded-md border border-border bg-surface p-2">
          {/* speakers of several chapters: no colours, only the comparison knows those of this chapter */}
          <SpeakerPicker
            speakers={speakers}
            value={choice}
            onChange={setChoice}
            canCreate
            colored={false}
          />
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="primary"
              size="sm"
              disabled={busy || choice === undefined}
              onClick={() => {
                if (choice === undefined) return;
                decide.mutate({
                  ids: [item.id],
                  action: "change",
                  ...(choice === "narrator" ? { narrator: true } : { speakerId: choice.id }),
                });
              }}
            >
              {t("speakerReview.ai.list.apply")}
            </Button>
            <Button variant="ghost" size="sm" onClick={() => setChanging(false)}>
              {t("speakerReview.cancel")}
            </Button>
            <Link to={editHref} className="text-accent underline">
              {t("speakerReview.ai.list.editRange")}
            </Link>
          </div>
        </div>
      )}
      <FormError
        message={
          decide.isError ? describeApiError(decide.error, t("speakerReview.actionError")) : ""
        }
      />
      {compare && pending && !item.stale && (
        <SpeakerProposalPreview
          bookId={item.bibleBookId}
          chapter={item.chapter}
          words={item.words}
          level={level}
          queryKey={["speakerReviewPreview", "ai", item.id]}
          load={(signal) => speakerAiApi.previewProposal(item.id, level, signal)}
        />
      )}
    </li>
  );
}, sameRow);
