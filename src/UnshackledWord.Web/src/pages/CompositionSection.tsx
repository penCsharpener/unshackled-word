import { useTranslation } from "react-i18next";
import { CompositionVocabSyncCard } from "./CompositionVocabSyncCard";
import { VocabAgentRunCard } from "./VocabAgentRunCard";

/** Tab "Wortbildung" of the maintainer page (roadmap 0034.9f): the vocab sync job card and the AI run card; coverage, jobs and review list follow in later rows. */
export function CompositionSection() {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">{t("maintainer.composition.title")}</h2>
      <p className="text-fg-muted">{t("maintainer.composition.intro")}</p>
      <ul className="divide-y divide-border">
        <CompositionVocabSyncCard />
        <VocabAgentRunCard kind="composition" />
      </ul>
    </div>
  );
}
