import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type ReactNode, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { CompositionEditor } from "@/components/CompositionEditor";
import { CompositionPartList } from "@/components/CompositionPartList";
import type { CompositionProposalEditControls } from "@/components/CompositionProposal";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Icon } from "@/components/Icon";
import { StatusBadge } from "@/components/StatusBadge";
import { ApiError, describeApiErrors } from "@/lib/api";
import { originalTextAttributes, useStrongsSummary } from "@/lib/bible/strongsStats";
import { draftFromSet, partViewsOf } from "@/lib/composition/review";
import {
  type CompositionEntry,
  type CompositionSet,
  compositionReviewApi,
  compositionReviewKeys,
  type SaveCompositionBody,
  useCompositionLexicon,
} from "@/lib/composition/reviewApi";

/** One labelled block of the info column. */
function InfoSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="grid gap-1">
      <h3 className="text-sm font-semibold text-fg-muted">{title}</h3>
      {children}
    </section>
  );
}

/** One line of the entry's data: label and value. */
function InfoRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-wrap gap-x-2">
      <dt className="text-fg-muted">{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

/** A set as the dialog shows it: the parts as a list, or the outcome. */
function SetView({ set, entry }: { set: CompositionSet; entry: CompositionEntry }) {
  const { t } = useTranslation();
  if (set.outcome !== "links") {
    return (
      <p>
        {t("composition.proposal.outcome")} <b>{t(`composition.outcome.${set.outcome}`)}</b>
      </p>
    );
  }
  return <CompositionPartList parts={partViewsOf(set)} language={entry.language ?? "greek"} />;
}

/** Occurrences from the Strong's summary; a dash while it loads or when it fails. */
function Frequency({ strongs }: { strongs: string }) {
  const { t, i18n } = useTranslation();
  const summary = useStrongsSummary(strongs);
  if (!summary.data) return <span className="text-fg-muted">–</span>;
  return (
    <span>
      {t("maintainer.composition.review.dialog.occurrences", {
        count: summary.data.occurrenceCount,
        formatted: summary.data.occurrenceCount.toLocaleString(i18n.language),
        verses: summary.data.verseCount.toLocaleString(i18n.language),
      })}
    </span>
  );
}

/** STEP lexicon text and the Strong's dictionary row of the entry. */
function LexiconTexts({ strongs }: { strongs: string }) {
  const { t } = useTranslation();
  const lexicon = useCompositionLexicon(strongs);
  if (lexicon.isLoading) {
    return (
      <p className="text-sm text-fg-muted">{t("maintainer.composition.review.dialog.loading")}</p>
    );
  }
  if (lexicon.isError) {
    const missing = lexicon.error instanceof ApiError && lexicon.error.status === 404;
    return missing ? (
      <p className="text-sm text-fg-muted">{t("maintainer.composition.review.dialog.noLexicon")}</p>
    ) : (
      <FormError message={t("maintainer.composition.review.dialog.lexiconFailed")} />
    );
  }
  const text = lexicon.data;
  if (!text) return null;
  const dictionary: [string, string | undefined][] = [
    [t("maintainer.composition.review.dialog.derivation"), text.derivation],
    [t("maintainer.composition.review.dialog.strongsDef"), text.strongsDef],
    [t("maintainer.composition.review.dialog.kjvDef"), text.kjvDef],
  ];
  const shown = dictionary.filter(([, value]) => value);
  return (
    <>
      {shown.length > 0 ? (
        <InfoSection title={t("maintainer.composition.review.dialog.dictionary")}>
          <dl className="grid gap-1 text-sm">
            {shown.map(([label, value]) => (
              <InfoRow key={label} label={label}>
                <span lang="en">{value}</span>
              </InfoRow>
            ))}
          </dl>
        </InfoSection>
      ) : null}
      {text.definition ? (
        <InfoSection title={t("maintainer.composition.review.dialog.stepLexicon")}>
          <p className="text-sm" lang="en">
            {text.definition}
          </p>
        </InfoSection>
      ) : null}
    </>
  );
}

/**
 * The edit dialog of a row of "Vorschläge prüfen" (tab "Wortbildung"): the entry at first glance on the left (word,
 * key, transliteration, language, gloss, occurrences, the proposal with the AI's reason and run, the confirmed set,
 * the Strong's dictionary and the STEP lexicon text), the editor on the right (one column on phones), and
 * "Übernehmen" / "Verwerfen" in the footer. Every action goes through the row's own controls, so only that row
 * changes; the dialog closes after a confirm, reject or save.
 */
export function CompositionReviewDialog({
  entry,
  busy,
  error,
  confirm,
  reject,
  saved,
  close,
}: CompositionProposalEditControls) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const language = entry.language ?? "greek";
  const { lang, dir } = originalTextAttributes(language);
  const proposal = entry.proposed;
  const [initial] = useState(() => draftFromSet(proposal ?? entry.confirmed, language));
  const save = useMutation({
    mutationFn: (body: SaveCompositionBody) => compositionReviewApi.save(entry.key, body),
    onSuccess: (answer) => {
      queryClient.setQueryData(compositionReviewKeys.entry(entry.key), answer);
      void queryClient.invalidateQueries({ queryKey: ["bible", "strongsSummary"] });
      saved();
      close();
    },
  });
  const working = busy || save.isPending;
  const saveErrors = save.isError
    ? describeApiErrors(save.error).length > 0
      ? describeApiErrors(save.error)
      : [t("composition.editor.failed")]
    : [];
  const act = async (action: () => Promise<boolean>) => {
    if (await action()) close();
  };

  return (
    <Dialog
      open
      onClose={close}
      dismissible={!working}
      size="lg"
      title={t("maintainer.composition.review.dialog.title", { key: entry.key })}
      footer={
        <>
          <Button disabled={working || !proposal} onClick={() => void act(confirm)}>
            <Icon name="check" /> {t("composition.proposal.confirm")}
          </Button>
          <Button
            variant="secondary"
            disabled={working || !proposal}
            onClick={() => void act(reject)}
          >
            <Icon name="bin" /> {t("composition.proposal.reject")}
          </Button>
          <FormError message={error} />
        </>
      }
    >
      <div className="grid gap-6 md:grid-cols-2">
        <div className="grid content-start gap-4">
          <div className="grid gap-1">
            <span lang={lang} dir={dir} className="font-original text-2xl">
              {entry.lemma ?? entry.key}
            </span>
            <dl className="grid gap-1 text-sm">
              <InfoRow label={t("maintainer.composition.review.dialog.key")}>
                <Link
                  to={`/bible/strongs/${encodeURIComponent(entry.key)}`}
                  target="_blank"
                  rel="noopener"
                  className="text-accent underline"
                >
                  {entry.key}
                  <span className="sr-only">
                    {" "}
                    {t("maintainer.composition.review.dialog.newTab")}
                  </span>
                </Link>
              </InfoRow>
              {entry.transliteration ? (
                <InfoRow label={t("maintainer.composition.review.dialog.transliteration")}>
                  <i>{entry.transliteration}</i>
                </InfoRow>
              ) : null}
              <InfoRow label={t("maintainer.composition.review.dialog.language")}>
                {entry.language ? t(`bible.wordDetail.language.${entry.language}`) : "–"}
              </InfoRow>
              {entry.gloss ? (
                <InfoRow label={t("maintainer.composition.review.dialog.gloss")}>
                  <span lang="en">{entry.gloss}</span>
                </InfoRow>
              ) : null}
              <InfoRow label={t("maintainer.composition.review.dialog.frequency")}>
                <Frequency strongs={entry.key} />
              </InfoRow>
            </dl>
          </div>
          {proposal ? (
            <InfoSection title={t("maintainer.composition.review.dialog.proposal")}>
              <SetView set={proposal} entry={entry} />
              {proposal.note ? (
                <p className="text-sm">
                  <span className="text-fg-muted">
                    {t("maintainer.composition.review.dialog.reason")}{" "}
                  </span>
                  {proposal.note}
                </p>
              ) : null}
              <div className="flex flex-wrap items-center gap-2 text-sm">
                <StatusBadge tone="info">{t(`composition.source.${proposal.source}`)}</StatusBadge>
                {proposal.confidence ? (
                  <StatusBadge tone="ok">
                    {t("composition.proposal.confidence", {
                      level: t(
                        `composition.confidence.${proposal.confidence === "high" ? "high" : "other"}`,
                      ),
                    })}
                  </StatusBadge>
                ) : null}
                {proposal.agentRunId !== undefined ? (
                  <span className="text-fg-muted">
                    {t("composition.proposal.run", { id: proposal.agentRunId })}
                  </span>
                ) : null}
              </div>
            </InfoSection>
          ) : null}
          <InfoSection
            title={
              entry.confirmed
                ? t("maintainer.composition.review.dialog.confirmed", {
                    source: t(`composition.source.${entry.confirmed.source}`),
                  })
                : t("maintainer.composition.review.dialog.confirmedNone")
            }
          >
            {entry.confirmed ? (
              <>
                <SetView set={entry.confirmed} entry={entry} />
                {entry.confirmed.note ? (
                  <p className="text-sm text-fg-muted">{entry.confirmed.note}</p>
                ) : null}
              </>
            ) : (
              <p className="text-sm text-fg-muted">
                {t("maintainer.composition.review.dialog.confirmedNoneHint")}
              </p>
            )}
          </InfoSection>
          <LexiconTexts strongs={entry.key} />
        </div>
        <div className="grid content-start gap-2">
          <h3 className="text-sm font-semibold text-fg-muted">
            {t("maintainer.composition.review.dialog.edit")}
          </h3>
          <CompositionEditor
            strongs={entry.key}
            language={language}
            initial={initial}
            saving={working}
            errors={saveErrors}
            onSave={(body) => save.mutate(body)}
            onCancel={close}
          />
        </div>
      </div>
    </Dialog>
  );
}
