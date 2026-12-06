import { useTranslation } from "react-i18next";
import { CompositionCoverage } from "./CompositionCoverage";
import { CompositionParseCard } from "./CompositionParseCard";
import { CompositionReviewList } from "./CompositionReviewList";
import { CompositionVocabSyncCard } from "./CompositionVocabSyncCard";
import { CompositionVocabWriteBackCard } from "./CompositionVocabWriteBackCard";
import { VocabAgentRunCard } from "./VocabAgentRunCard";

/** Tab "Wortbildung" of the maintainer page (roadmap 0034.9f): the vocab sync and write-back job cards and the AI run card, the review list (0034.13f), coverage and the text parse card (0034.14f). */
export function CompositionSection() {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">{t("maintainer.composition.title")}</h2>
      <p className="text-fg-muted">{t("maintainer.composition.intro")}</p>
      <CompositionCoverage />
      <ul className="divide-y divide-border">
        <CompositionParseCard />
        <CompositionVocabSyncCard />
        <CompositionVocabWriteBackCard />
        <VocabAgentRunCard kind="composition" />
      </ul>
      <CompositionReviewList />
    </div>
  );
}
