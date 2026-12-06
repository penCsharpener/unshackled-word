import { useId } from "react";
import { useTranslation } from "react-i18next";
import type { GetStrongsSummaryResponse } from "@/lib/bible/types";
import { StrongsGermanAgentFields } from "./StrongsGermanAgentFields";
import { StrongsTextBlock } from "./StrongsTextBlock";

export interface StrongsDescriptionSectionProps {
  summary: GetStrongsSummaryResponse;
  /** Admin/Maintainer: the translate controls and the proposals (the server sends proposals only to them). */
  maintainer: boolean;
}

/**
 * "Bedeutung" on the Strong's page (roadmap 0036.3): the STEP lexicon text and the Open Scriptures dictionary entry
 * (derivation, Strong's definition, KJV renderings), each as a `StrongsTextBlock` with its German text; two columns from
 * a wide container, one below. Maintainers get the profile/model fields in a collapsed "KI-Einstellungen". Nothing when the
 * summary has neither text (a number with several lexicon variants has no lexicon text).
 */
export function StrongsDescriptionSection({ summary, maintainer }: StrongsDescriptionSectionProps) {
  const { t } = useTranslation();
  const titleId = useId();
  const lexicon = summary.lexiconText;
  const dictionary = summary.dictionary;
  const dictionaryParts = dictionary
    ? (["derivation", "strongsDef", "kjvDef"] as const).filter((kind) => dictionary[kind])
    : [];
  if (!lexicon && dictionaryParts.length === 0) return null;

  return (
    <section aria-labelledby={titleId} className="grid gap-3" data-testid="strongs-description">
      <h2 id={titleId} className="font-scripture text-xl font-semibold">
        {t("strongsGerman.title")}
      </h2>
      {maintainer ? (
        <details className="rounded-md border border-border p-3 text-sm">
          <summary className="cursor-pointer font-medium">
            {t("strongsGerman.agentSettings")}
          </summary>
          <div className="mt-2">
            <StrongsGermanAgentFields />
          </div>
        </details>
      ) : null}
      <div
        className={`grid gap-4 ${lexicon && dictionaryParts.length > 0 ? "@3xl:grid-cols-2" : ""}`}
      >
        {lexicon ? (
          <article className="grid content-start gap-3 rounded-lg border border-border bg-surface p-4">
            <h3 className="font-semibold">{t("strongsGerman.lexiconTitle")}</h3>
            <StrongsTextBlock
              kind="lexicon"
              label={t("strongsGerman.kinds.lexicon")}
              text={lexicon}
              strongs={summary.strongs}
              textKey={lexicon.key ?? summary.strongs}
              maintainer={maintainer}
            />
          </article>
        ) : null}
        {dictionary && dictionaryParts.length > 0 ? (
          <article className="grid content-start gap-3 rounded-lg border border-border bg-surface p-4">
            <h3 className="font-semibold">{t("strongsGerman.dictionaryTitle")}</h3>
            {dictionaryParts.map((kind) => (
              <StrongsTextBlock
                key={kind}
                kind={kind}
                label={t(`strongsGerman.kinds.${kind}`)}
                text={dictionary[kind]}
                strongs={summary.strongs}
                textKey={dictionary.key}
                maintainer={maintainer}
              />
            ))}
          </article>
        ) : null}
      </div>
      <p className="text-xs text-fg-muted">{t("strongsGerman.attribution")}</p>
    </section>
  );
}
