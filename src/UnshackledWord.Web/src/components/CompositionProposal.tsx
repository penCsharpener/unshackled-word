import { memo, type ReactNode, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { ApiError, describeApiErrors } from "@/lib/api";
import { originalTextAttributes } from "@/lib/bible/strongsStats";
import { partViewsOf } from "@/lib/composition/review";
import type { CompositionEntry, CompositionSet } from "@/lib/composition/reviewApi";
import { Button } from "./Button";
import { CompositionPartList } from "./CompositionPartList";
import { FormError } from "./FormError";
import { Icon } from "./Icon";
import { StatusBadge } from "./StatusBadge";

type Status = "open" | "busy" | "confirmed" | "rejected" | "saved";

/** The server's messages, or the text of a plain error (a skip reason); empty for an unreadable API error. */
const errorText = (err: unknown): string =>
  err instanceof ApiError
    ? describeApiErrors(err).join(" ")
    : err instanceof Error
      ? err.message
      : "";

/** What the edit dialog of a review row gets: the row's own actions, so a confirm, reject or save there updates only that row. */
export interface CompositionProposalEditControls {
  entry: CompositionEntry;
  busy: boolean;
  /** The server message of the last failed confirm or reject. */
  error: string;
  /** Resolve true when done (the row shows "Übernommen" / "Verworfen"), false when it failed (`error` says why). */
  confirm: () => Promise<boolean>;
  reject: () => Promise<boolean>;
  /** A manual set was saved: the row shows "Gespeichert". */
  saved: () => void;
  close: () => void;
}

export interface CompositionProposalProps {
  /** The entry with its open proposal (`proposed`) and, if any, the confirmed set beside it. */
  entry: CompositionEntry;
  /** `panel`: above the editor on the Strong's page; `row`: one `<li>` of the review list. */
  variant?: "panel" | "row";
  /** Confirms the proposal; a rejected promise shows its server message in the proposal. */
  onConfirm: (key: string) => Promise<unknown>;
  onReject: (key: string) => Promise<unknown>;
  /** Opens the editor with the proposal (used when `renderEdit` is absent). */
  onEdit?: (key: string) => void;
  /** Row variant: "Bearbeiten" opens this (a dialog) inside the row instead of calling `onEdit`; pass a stable function. */
  renderEdit?: (controls: CompositionProposalEditControls) => ReactNode;
}

/** One set in one line: the parts (inline) or the outcome. */
function SetLine({ set, entry }: { set: CompositionSet; entry: CompositionEntry }) {
  const { t } = useTranslation();
  if (set.outcome !== "links") return <span>{t(`composition.outcome.${set.outcome}`)}</span>;
  return (
    <CompositionPartList
      parts={partViewsOf(set)}
      language={entry.language ?? "greek"}
      variant="inline"
    />
  );
}

/**
 * An open word composition proposal with "Übernehmen" / "Verwerfen" / "Bearbeiten" (roadmap 0034.13f). The
 * proposal keeps its own state (busy, taken, discarded, server error), so in the review list only the row that
 * was confirmed re-renders; a taken or discarded row stays visible, dimmed, until the list is loaded again.
 */
export const CompositionProposal = memo(function CompositionProposal({
  entry,
  variant = "panel",
  onConfirm,
  onReject,
  onEdit,
  renderEdit,
}: CompositionProposalProps) {
  const { t } = useTranslation();
  const [status, setStatus] = useState<Status>("open");
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const proposal = entry.proposed;
  if (!proposal) return null;

  const run = (action: (key: string) => Promise<unknown>, done: Status): Promise<boolean> => {
    setStatus("busy");
    setError("");
    return action(entry.key).then(
      () => {
        setStatus(done);
        return true;
      },
      (err: unknown) => {
        setStatus("open");
        setError(errorText(err) || t("composition.proposal.failed"));
        return false;
      },
    );
  };
  const edit = () => {
    if (renderEdit) setEditing(true);
    else onEdit?.(entry.key);
  };

  const busy = status === "busy";
  const finished = status === "confirmed" || status === "rejected" || status === "saved";
  const done =
    status === "confirmed" ? (
      <StatusBadge tone="ok">{t("composition.proposal.confirmed")}</StatusBadge>
    ) : status === "saved" ? (
      <StatusBadge tone="ok">{t("composition.proposal.saved")}</StatusBadge>
    ) : (
      <StatusBadge tone="neutral">{t("composition.proposal.rejected")}</StatusBadge>
    );
  const actions = finished ? (
    done
  ) : variant === "row" ? (
    <>
      <Button
        size="sm"
        variant="ghost"
        disabled={busy}
        aria-label={t("composition.proposal.edit")}
        title={t("composition.proposal.edit")}
        onClick={edit}
      >
        <Icon name="pen" />
      </Button>
      <Button
        size="sm"
        variant="secondary"
        disabled={busy}
        aria-label={t("composition.proposal.reject")}
        title={t("composition.proposal.reject")}
        onClick={() => void run(onReject, "rejected")}
      >
        <Icon name="bin" />
      </Button>
      <Button
        size="sm"
        disabled={busy}
        aria-label={t("composition.proposal.confirm")}
        title={t("composition.proposal.confirm")}
        onClick={() => void run(onConfirm, "confirmed")}
      >
        <Icon name="check" />
      </Button>
    </>
  ) : (
    <>
      <Button size="sm" disabled={busy} onClick={() => void run(onConfirm, "confirmed")}>
        {t("composition.proposal.confirm")}
      </Button>
      <Button
        size="sm"
        variant="secondary"
        disabled={busy}
        onClick={() => void run(onReject, "rejected")}
      >
        {t("composition.proposal.reject")}
      </Button>
      <Button size="sm" variant="ghost" disabled={busy} onClick={edit}>
        {t("composition.proposal.edit")}
      </Button>
    </>
  );
  const meta = (
    <>
      {proposal.confidence ? (
        <StatusBadge tone="ok">
          {t("composition.proposal.confidence", {
            level: t(`composition.confidence.${proposal.confidence === "high" ? "high" : "other"}`),
          })}
        </StatusBadge>
      ) : null}
      {proposal.agentRunId !== undefined ? (
        <span className="text-xs text-fg-muted">
          {t("composition.proposal.run", { id: proposal.agentRunId })}
        </span>
      ) : null}
    </>
  );

  if (variant === "row") {
    const { lang, dir } = originalTextAttributes(entry.language ?? "greek");
    return (
      <li
        className={`grid gap-2 py-3 @3xl:grid-cols-4 @3xl:gap-4 ${finished ? "opacity-60" : ""}`}
        data-testid="composition-review-row"
        data-key={entry.key}
      >
        <div className="grid content-start gap-1">
          <Link
            to={`/bible/strongs/${encodeURIComponent(entry.key)}`}
            className="text-accent underline"
          >
            <span lang={lang} dir={dir} className="font-original text-lg">
              {entry.lemma ?? entry.key}
            </span>
          </Link>
          <span className="text-sm">
            {entry.key}
            {entry.transliteration ? (
              <>
                {" · "}
                <i>{entry.transliteration}</i>
              </>
            ) : null}
          </span>
          <span className="text-sm text-fg-muted">
            {entry.gloss ? <span lang="en">{entry.gloss}</span> : null}
            {entry.gloss && entry.language ? " · " : null}
            {entry.language ? t(`bible.wordDetail.language.${entry.language}`) : null}
          </span>
        </div>
        <div className="grid content-start gap-1 text-sm @3xl:col-span-2">
          <div>
            <span className="text-xs text-fg-muted">{t("composition.proposal.proposed")} </span>
            <SetLine set={proposal} entry={entry} />
          </div>
          {entry.confirmed ? (
            <div className="text-fg-muted">
              <span className="text-xs">
                {t("composition.proposal.before", {
                  source: t(`composition.source.${entry.confirmed.source}`),
                })}{" "}
              </span>
              <SetLine set={entry.confirmed} entry={entry} />
            </div>
          ) : null}
          {proposal.note ? <p className="text-fg-muted">{proposal.note}</p> : null}
          <div className="flex flex-wrap items-center gap-2">{meta}</div>
        </div>
        <div className="flex flex-wrap content-start items-start gap-2 @3xl:justify-end">
          {actions}
          <FormError message={error} />
        </div>
        {editing && renderEdit
          ? renderEdit({
              entry,
              busy,
              error,
              confirm: () => run(onConfirm, "confirmed"),
              reject: () => run(onReject, "rejected"),
              saved: () => {
                setError("");
                setStatus("saved");
              },
              close: () => setEditing(false),
            })
          : null}
      </li>
    );
  }

  return (
    <section
      aria-label={t("composition.proposal.label")}
      className="mb-3 grid gap-2 rounded-md border border-border bg-surface p-3"
      data-testid="composition-proposal"
    >
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-semibold">{t("composition.proposal.title")}</span>
        {proposal.source === "ai" ? (
          <StatusBadge tone="info">{t("bible.strongs.composedOf.ai")}</StatusBadge>
        ) : null}
        {meta}
      </div>
      {proposal.note ? <p className="text-sm text-fg-muted">{proposal.note}</p> : null}
      {proposal.outcome === "links" ? (
        <CompositionPartList parts={partViewsOf(proposal)} language={entry.language ?? "greek"} />
      ) : (
        <p>
          {t("composition.proposal.outcome")} <b>{t(`composition.outcome.${proposal.outcome}`)}</b>
        </p>
      )}
      <p className="text-sm text-fg-muted">
        {entry.confirmed
          ? t("composition.proposal.replacesHint")
          : t("composition.proposal.notPublicHint")}
      </p>
      <div className="flex flex-wrap items-center gap-2">{actions}</div>
      <FormError message={error} />
    </section>
  );
});
