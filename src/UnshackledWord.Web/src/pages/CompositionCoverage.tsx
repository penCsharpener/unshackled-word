import { useQuery } from "@tanstack/react-query";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { FormError } from "@/components/FormError";
import { ProgressBar } from "@/components/ProgressBar";
import { StatTile } from "@/components/StatTile";
import {
  type CompositionCoverageLanguage,
  compositionCoverageKey,
  getCompositionCoverage,
} from "@/lib/composition/coverageApi";

const SOURCES = ["text-parse", "vocab", "ai", "human"] as const;

const LanguageCoverage = memo(function LanguageCoverage({
  data,
}: {
  data: CompositionCoverageLanguage;
}) {
  const { t, i18n } = useTranslation();
  const number = (value: number) => value.toLocaleString(i18n.language);
  const none = data.primitive + data.foreign + data.unknown;
  const sum = data.links + none + data.proposed + data.unchecked;
  const sources = SOURCES.map((name) => ({
    name,
    confirmed: data.sources.find((source) => source.source === name)?.confirmed ?? 0,
  }));
  const label = t(`maintainer.composition.coverage.languages.${data.language}`);

  return (
    <section aria-label={label} className="grid gap-2">
      <h3 className="font-medium">
        {t("maintainer.composition.coverage.heading", {
          language: label,
          entries: number(data.lexicon),
        })}
      </h3>
      <ProgressBar
        label={t("maintainer.composition.coverage.checked")}
        value={data.links + none}
        max={data.lexicon}
        tone="ok"
      />
      <ul className="grid grid-cols-2 gap-2 @3xl:grid-cols-4">
        <li>
          <StatTile
            title={t("maintainer.composition.coverage.confirmed")}
            value={number(data.links)}
            sub={t("maintainer.composition.coverage.confirmedSub")}
            severity="ok"
            severityLabel={t("quality.severity.ok")}
          />
        </li>
        <li>
          <StatTile
            title={t("maintainer.composition.coverage.proposed")}
            value={number(data.proposed)}
            sub={t("maintainer.composition.coverage.proposedSub")}
            severity="info"
            severityLabel={t("quality.severity.info")}
          />
        </li>
        <li>
          <StatTile
            title={t("maintainer.composition.coverage.noData")}
            value={number(none)}
            sub={t("maintainer.composition.coverage.noDataSub", {
              primitive: number(data.primitive),
              foreign: number(data.foreign),
              unknown: number(data.unknown),
            })}
          />
        </li>
        <li>
          <StatTile
            title={t("maintainer.composition.coverage.unchecked")}
            value={number(data.unchecked)}
            sub={t("maintainer.composition.coverage.uncheckedSub")}
            severity={data.unchecked > 0 ? "warning" : "ok"}
            severityLabel={t(`quality.severity.${data.unchecked > 0 ? "warning" : "ok"}`)}
          />
        </li>
      </ul>
      <p className="text-xs text-fg-muted tabular-nums">
        {t("maintainer.composition.coverage.sum", {
          sum: number(sum),
          lexicon: number(data.lexicon),
          sources: sources
            .map(
              (source) =>
                `${t(`maintainer.composition.coverage.sources.${source.name}`)} ${number(source.confirmed)}`,
            )
            .join(" · "),
        })}
      </p>
    </section>
  );
});

/** Coverage of the tab "Wortbildung" (roadmap 0034.14f): per language the progress of the checked entries and the four state tiles (the six counts of the API add up to the lexicon). */
export function CompositionCoverage() {
  const { t, i18n } = useTranslation();
  const coverage = useQuery({
    queryKey: compositionCoverageKey,
    queryFn: ({ signal }) => getCompositionCoverage(signal),
  });
  const data = coverage.data;

  return (
    <section aria-labelledby="composition-coverage-title" className="grid gap-3 @container">
      <h3 id="composition-coverage-title" className="text-base font-semibold">
        {t("maintainer.composition.coverage.title")}
      </h3>
      <FormError message={coverage.isError ? t("maintainer.composition.coverage.failed") : ""} />
      {data?.languages.map((language) => (
        <LanguageCoverage key={language.language} data={language} />
      ))}
      {data && data.checkKeysOutsideLexicon > 0 ? (
        <p role="note" className="text-sm text-fg-muted">
          {t("maintainer.composition.coverage.outside", {
            number: data.checkKeysOutsideLexicon.toLocaleString(i18n.language),
          })}
        </p>
      ) : null}
    </section>
  );
}
