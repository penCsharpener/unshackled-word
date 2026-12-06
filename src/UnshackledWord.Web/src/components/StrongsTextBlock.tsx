import { useQueryClient } from "@tanstack/react-query";
import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { describeApiError } from "@/lib/api";
import { strongsStatsKeys } from "@/lib/bible/strongsStats";
import type { StrongsText } from "@/lib/bible/types";
import { readAgentChoice, useHasAgentProfile } from "@/lib/strongsGerman/agentChoice";
import {
  type StrongsGermanKind,
  type StrongsGermanState,
  type StrongsGermanTranslateItem,
  strongsGermanApi,
  TRANSLATABLE_KINDS,
} from "@/lib/strongsGerman/api";
import { strongsTextView } from "@/lib/strongsGerman/display";
import { Button } from "./Button";
import { CollapsibleText } from "./CollapsibleText";
import { FormError } from "./FormError";
import { Icon } from "./Icon";
import { StatusBadge } from "./StatusBadge";
import { TextField } from "./TextField";

export interface StrongsTextBlockProps {
  kind: StrongsGermanKind;
  /** Heading of the text ("Bedeutung", "Herkunft", …). */
  label: string;
  text?: StrongsText;
  /** Strong's number of the page: the translate request. */
  strongs: string;
  /** Key of the stored text: lexicon key (H1254A) or dictionary key (H1254); approve, edit and reject send it. */
  textKey: string;
  /** Admin/Maintainer: translate, approve, edit and reject. */
  maintainer: boolean;
}

type Action = "translate" | "approve" | "reject" | "edit";

/**
 * One English text of a Strong's entry with its German translation (roadmap 0036.3), display rule from `strongsTextView`:
 * approved German alone; a proposal (maintainers) under the English, marked "KI-Übersetzung, nicht geprüft", with
 * Übernehmen / Bearbeiten / Verwerfen; no German = English with the badge "Englisch". Maintainers translate one text with the
 * remembered profile. The state an action returns stays in this block, so an action re-renders only this block (`memo`).
 */
export const StrongsTextBlock = memo(function StrongsTextBlock({
  kind,
  label,
  text,
  strongs,
  textKey,
  maintainer,
}: StrongsTextBlockProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const hasProfile = useHasAgentProfile();
  const [state, setState] = useState<StrongsGermanState | null>(null);
  const [notices, setNotices] = useState<StrongsGermanTranslateItem[]>([]);
  const [draft, setDraft] = useState<string | null>(null);
  const [busy, setBusy] = useState<Action | null>(null);
  const [error, setError] = useState("");

  const view = strongsTextView(text, state, maintainer);
  if (!view.english && !view.approved && !view.proposed) return null;

  const canTranslate =
    maintainer &&
    TRANSLATABLE_KINDS.includes(kind) &&
    view.english !== undefined &&
    view.proposed === undefined &&
    (view.approved === undefined || view.approved.outdated);

  const run = async (action: Action, call: () => Promise<StrongsGermanState | null>) => {
    setBusy(action);
    setError("");
    try {
      const next = await call();
      if (next) setState(next);
      // the summary is stale now: the next visit reads it again, this view keeps the block's own state
      void queryClient.invalidateQueries({
        queryKey: strongsStatsKeys.summary(strongs),
        refetchType: "none",
      });
    } catch (e) {
      setError(describeApiError(e, t(`strongsGerman.failed.${action}`)));
    } finally {
      setBusy(null);
    }
  };

  const translate = () =>
    run("translate", async () => {
      const choice = readAgentChoice();
      const response = await strongsGermanApi.translate({
        strongs,
        kinds: [kind],
        profile: choice.profile ?? "",
        ...(choice.model ? { model: choice.model } : {}),
      });
      const items = response.items.filter((item) => item.kind === kind);
      setNotices(items.filter((item) => item.outcome !== "proposed"));
      return items.find((item) => item.outcome === "proposed")?.state ?? null;
    });
  const approve = () => run("approve", () => strongsGermanApi.approve(textKey, kind));
  const reject = () => run("reject", () => strongsGermanApi.reject(textKey, kind));
  const save = () => {
    const value = draft?.trim() ?? "";
    if (!value) return;
    void run("edit", async () => {
      const next = await strongsGermanApi.edit(textKey, kind, value);
      setDraft(null);
      return next;
    });
  };
  const startEdit = () => {
    setError("");
    setDraft(view.proposed?.text ?? view.approved?.text ?? "");
  };
  const disabled = busy !== null;

  const editButton = (
    <Button
      size="sm"
      variant="ghost"
      disabled={disabled}
      aria-label={t("strongsGerman.edit")}
      title={t("strongsGerman.edit")}
      onClick={startEdit}
    >
      <Icon name="pen" />
    </Button>
  );

  return (
    <div className="grid gap-2" data-testid="strongs-text" data-kind={kind}>
      <h4 className="text-sm font-semibold text-fg-muted">{label}</h4>

      {view.approved?.text && draft === null ? (
        <div className="flex items-start gap-2">
          <div className="grid min-w-0 flex-1 gap-1">
            {view.proposed ? (
              <span className="text-xs text-fg-muted">{t("strongsGerman.approvedLabel")}</span>
            ) : null}
            <CollapsibleText text={view.approved.text} lang="de" />
            {view.approved.outdated ? (
              <span>
                <StatusBadge tone="warning">{t("strongsGerman.outdated")}</StatusBadge>
              </span>
            ) : null}
          </div>
          {maintainer && !view.proposed ? editButton : null}
        </div>
      ) : null}

      {view.showEnglish && view.english ? (
        <div className="grid gap-1 text-fg-muted" data-testid="strongs-text-english">
          <span>
            <StatusBadge tone="neutral">{t("strongsGerman.english")}</StatusBadge>
          </span>
          <CollapsibleText text={view.english} lang="en" />
          {view.englishTruncated ? (
            <span className="text-xs">{t("strongsGerman.truncated")}</span>
          ) : null}
        </div>
      ) : null}

      {view.proposed && draft === null ? (
        <div
          className="grid gap-2 rounded-md border border-sev-warning p-3"
          data-testid="strongs-text-proposal"
        >
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge tone="warning">{t("strongsGerman.unreviewed")}</StatusBadge>
            {view.approved ? (
              <span className="text-xs text-fg-muted">{t("strongsGerman.newProposal")}</span>
            ) : null}
            {view.proposed.outdated ? (
              <StatusBadge tone="warning">{t("strongsGerman.outdated")}</StatusBadge>
            ) : null}
          </div>
          {view.proposed.text ? (
            <CollapsibleText text={view.proposed.text} lang="de" />
          ) : (
            <span className="text-sm text-fg-muted">{t("strongsGerman.proposalWaiting")}</span>
          )}
          {maintainer ? (
            <div className="flex flex-wrap gap-2">
              <Button
                size="sm"
                disabled={disabled}
                aria-label={t("strongsGerman.approve")}
                title={t("strongsGerman.approve")}
                onClick={() => void approve()}
              >
                <Icon name="check" /> {t("strongsGerman.approve")}
              </Button>
              {view.proposed.text ? editButton : null}
              <Button
                size="sm"
                variant="secondary"
                disabled={disabled}
                aria-label={t("strongsGerman.reject")}
                title={t("strongsGerman.reject")}
                onClick={() => void reject()}
              >
                <Icon name="bin" />
              </Button>
            </div>
          ) : null}
        </div>
      ) : null}

      {maintainer && draft !== null ? (
        <div className="grid gap-2" data-testid="strongs-text-editor">
          <TextField
            multiline
            rows={6}
            label={t("strongsGerman.editLabel")}
            value={draft}
            onChange={setDraft}
            disabled={disabled}
          />
          <div className="flex flex-wrap gap-2">
            <Button size="sm" variant="primary" disabled={disabled || !draft.trim()} onClick={save}>
              {busy === "edit" ? t("strongsGerman.saving") : t("strongsGerman.save")}
            </Button>
            <Button
              size="sm"
              variant="secondary"
              disabled={disabled}
              onClick={() => setDraft(null)}
            >
              {t("strongsGerman.cancel")}
            </Button>
          </div>
        </div>
      ) : null}

      {canTranslate && draft === null ? (
        <span>
          <Button
            size="sm"
            variant="secondary"
            disabled={disabled || !hasProfile}
            title={hasProfile ? undefined : t("agent.dialog.noUsableProfile")}
            onClick={() => void translate()}
          >
            {busy === "translate" ? t("strongsGerman.translating") : t("strongsGerman.translate")}
          </Button>
        </span>
      ) : null}

      {notices.map((item) => (
        <p key={`${item.kind}-${item.outcome}`} role="status" className="text-sm text-fg-muted">
          {t(`strongsGerman.outcome.${item.outcome}`, {
            reason: item.reason ?? t("agent.dialog.noReason"),
          })}
        </p>
      ))}
      <FormError message={error} />
    </div>
  );
});
