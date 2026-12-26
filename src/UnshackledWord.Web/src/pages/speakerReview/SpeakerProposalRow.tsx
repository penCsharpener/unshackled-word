import { useMutation, useQueryClient } from "@tanstack/react-query";
import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { TextField } from "@/components/TextField";
import { ApiError, describeApiError } from "@/lib/api";
import { bibleApi } from "@/lib/bible/api";
import { speakerKeys } from "@/lib/bible/speakers";
import type {
  BibleStructureBook,
  Speaker,
  SpeakerProposalReviewItem,
  SpeakerWordValue,
} from "@/lib/bible/types";
import { formatStamp } from "@/lib/format";
import { SpeakerProposalPreview } from "./SpeakerProposalPreview";
import { passageHref, passageLabel, speakerName } from "./shared";

/** As `RejectSpeakerProposalRequest`. */
const REASON_MAX_LENGTH = 500;

const TONES: Record<SpeakerProposalReviewItem["state"], StatusTone> = {
  pending: "info",
  accepted: "ok",
  rejected: "warning",
  superseded: "neutral",
};

export interface SpeakerProposalRowProps {
  item: SpeakerProposalReviewItem;
  speakers: readonly Speaker[];
  books: readonly BibleStructureBook[] | undefined;
  /** Level of the German text of the preview. */
  level: number;
  /** stable */
  onDone: (message: "accepted" | "rejected") => void;
}

/**
 * One suggestion of the review page (roadmap 0041.7f). Holds its own comparison, reason and requests, so that using it
 * renders no other row.
 */
export const SpeakerProposalRow = memo(function SpeakerProposalRow({
  item,
  speakers,
  books,
  level,
  onDone,
}: SpeakerProposalRowProps) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [compare, setCompare] = useState(false);
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  const [missing, setMissing] = useState(false);

  /** Lists, the other previews and the cached chapters of the reader are out of date. */
  function decided() {
    void queryClient.invalidateQueries({ queryKey: ["speakers"] });
    void queryClient.invalidateQueries({
      queryKey: ["speakerReviewPreview"],
      predicate: (query) => query.queryKey[1] !== item.id,
    });
  }
  const accept = useMutation({
    mutationFn: () => bibleApi.acceptSpeakerProposal(item.id),
    onSuccess: () => {
      decided();
      onDone("accepted");
    },
    // decided or changed meanwhile: show the fresh state
    onError: () => void queryClient.invalidateQueries({ queryKey: speakerKeys.review }),
  });
  const reject = useMutation({
    mutationFn: (text: string) => bibleApi.rejectSpeakerProposal(item.id, text),
    onSuccess: () => {
      decided();
      onDone("rejected");
    },
  });
  const busy = accept.isPending || reject.isPending;
  const pending = item.state === "pending";

  const reference = passageLabel(
    books,
    i18n.language,
    item.bibleBookId,
    item.chapter,
    item.from.verse,
    item.to.verse,
  );
  const nameOfValue = (value: SpeakerWordValue | undefined) => {
    if (!value) return t("bible.speakers.edit.narrator");
    return value.speakerId === undefined
      ? t("speakerReview.openSpeaker")
      : speakerName(speakers, value.speakerId, i18n.language);
  };
  const namesOf = (side: "before" | "after") =>
    [...new Set(item.words.map((w) => nameOfValue(w[side])))].join(", ");
  const wanted = item.reset
    ? t("bible.speakers.edit.wantedReset")
    : item.speakerId === undefined
      ? t("bible.speakers.edit.narrator")
      : speakerName(speakers, item.speakerId, i18n.language);
  const acceptError = accept.isError
    ? accept.error instanceof ApiError && accept.error.status === 409
      ? t("bible.speakers.edit.stale")
      : describeApiError(accept.error, t("speakerReview.actionError"))
    : "";

  return (
    <li
      data-proposal-id={item.id}
      className="grid min-w-0 gap-2 rounded-md border border-border bg-surface-muted p-3 text-sm"
    >
      <div className="flex flex-wrap items-baseline gap-x-2 gap-y-1">
        <Link
          to={passageHref(item.bibleBookId, item.chapter, item.from.verse)}
          className="font-medium text-accent underline"
        >
          {reference}
        </Link>
        <StatusBadge tone={TONES[item.state]}>{t(`speakerReview.state.${item.state}`)}</StatusBadge>
        <span className="text-fg-muted">
          {t("speakerReview.by", { author: item.authorDisplayName })}
        </span>
        <span className="text-xs text-fg-muted">{formatStamp(item.createdAt, i18n.language)}</span>
      </div>
      <p>{t("speakerReview.wanted", { speaker: wanted })}</p>
      <p dir="auto" className="break-words font-original text-lg">
        {item.words.map((w) => w.text ?? "…").join(" ")}
      </p>
      <p>{t("speakerReview.change", { before: namesOf("before"), after: namesOf("after") })}</p>
      {item.stale && (
        <p className="flex flex-wrap items-center gap-2">
          <StatusBadge tone="warning">{t("speakerReview.stale")}</StatusBadge>
          <span>{t("speakerReview.staleText")}</span>
        </p>
      )}
      {!pending && (
        <p className="text-fg-muted">
          {item.decidedByDisplayName &&
            t("speakerReview.decidedBy", { name: item.decidedByDisplayName })}
          {item.decidedAt && ` · ${formatStamp(item.decidedAt, i18n.language)}`}
        </p>
      )}
      {item.reason && (
        <p className="break-words">{t("bible.speakers.edit.reason", { reason: item.reason })}</p>
      )}
      {pending && (
        <>
          <div className="flex flex-wrap gap-2">
            <Button
              variant="ghost"
              size="sm"
              data-proposal={item.id}
              aria-expanded={compare}
              onClick={() => setCompare(!compare)}
            >
              {t(compare ? "speakerReview.hideCompare" : "speakerReview.compare")}
            </Button>
            <Button
              variant="primary"
              size="sm"
              data-proposal={item.id}
              aria-label={t("speakerReview.acceptAt", { reference })}
              disabled={busy || item.stale}
              onClick={() => {
                reject.reset();
                accept.mutate();
              }}
            >
              {t("speakerReview.accept")}
            </Button>
            <Button
              variant="secondary"
              size="sm"
              aria-label={t("speakerReview.rejectAt", { reference })}
              aria-expanded={rejecting}
              disabled={busy}
              onClick={() => {
                accept.reset();
                reject.reset();
                setMissing(false);
                setRejecting(!rejecting);
              }}
            >
              {t("speakerReview.reject")}
            </Button>
          </div>
          {rejecting && (
            <form
              className="grid gap-2"
              onSubmit={(event) => {
                event.preventDefault();
                if (!reason.trim()) setMissing(true);
                else if (!busy) reject.mutate(reason.trim());
              }}
            >
              <TextField
                label={t("speakerReview.reasonLabel")}
                value={reason}
                required={false}
                maxLength={REASON_MAX_LENGTH}
                multiline
                rows={2}
                onChange={(value) => {
                  setMissing(false);
                  setReason(value.slice(0, REASON_MAX_LENGTH));
                }}
              />
              <div className="flex flex-wrap items-center gap-2">
                <Button type="submit" variant="primary" size="sm" disabled={busy}>
                  {t("speakerReview.confirmReject")}
                </Button>
                <Button variant="ghost" size="sm" onClick={() => setRejecting(false)}>
                  {t("speakerReview.cancel")}
                </Button>
                <span className="ms-auto text-xs text-fg-muted">
                  {reason.length}/{REASON_MAX_LENGTH}
                </span>
              </div>
              <FormError message={missing ? t("speakerReview.reasonMissing") : ""} />
            </form>
          )}
          <FormError message={acceptError} />
          <FormError
            message={
              reject.isError ? describeApiError(reject.error, t("speakerReview.actionError")) : ""
            }
          />
          {compare && (
            <SpeakerProposalPreview
              bookId={item.bibleBookId}
              chapter={item.chapter}
              words={item.words}
              level={level}
              queryKey={["speakerReviewPreview", item.id]}
              load={(signal) => bibleApi.speakerProposalPreview(item.id, level, signal)}
            />
          )}
        </>
      )}
    </li>
  );
});
