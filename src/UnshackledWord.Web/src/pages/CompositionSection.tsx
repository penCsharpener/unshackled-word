import { useTranslation } from "react-i18next";
import { CompositionVocabSyncCard } from "./CompositionVocabSyncCard";
import { CompositionVocabWriteBackCard } from "./CompositionVocabWriteBackCard";
import { VocabAgentRunCard } from "./VocabAgentRunCard";

/** Tab "Wortbildung" of the maintainer page (roadmap 0034.9f): the vocab sync and write-back job cards and the AI run card; coverage, jobs and review list follow in later rows. */
export function CompositionSection() {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">{t("maintainer.composition.title")}</h2>
      <p className="text-fg-muted">{t("maintainer.composition.intro")}</p>
      <ul className="divide-y divide-border">
        <CompositionVocabSyncCard />
        <CompositionVocabWriteBackCard />
        <VocabAgentRunCard kind="composition" />
      </ul>
    </div>
  );
}
