import { useTranslation } from "react-i18next";
import { Link, useParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ApiError } from "@/lib/api";
import { useGrammarLemma } from "@/lib/grammar/queries";
import { LemmaHeadCard } from "./grammar/LemmaHeadCard";
import { grammarPath, LemmaSearch } from "./grammar/LemmaSearch";
import { ParadigmSections } from "./grammar/ParadigmSections";

/** Example lemmas of the start page (roadmap 0037.2f). */
const EXAMPLES = [
  { key: "G3089 λύω", lemma: "λύω", language: "grc" },
  { key: "G3056 λόγος", lemma: "λόγος", language: "grc" },
  { key: "G0018 ἀγαθός", lemma: "ἀγαθός", language: "grc" },
  { key: "H6965 קוּם", lemma: "קוּם", language: "hbo" },
  { key: "H1697 דָּבָר", lemma: "דָּבָר", language: "hbo" },
] as const;

function StartHint() {
  const { t } = useTranslation();
  return (
    <div className="grid max-w-3xl gap-3">
      <p className="text-fg-muted">{t("grammar.examples")}</p>
      <ul className="flex flex-wrap gap-2">
        {EXAMPLES.map((example) => (
          <li key={example.key}>
            <Link to={grammarPath(example.key)} className={buttonClasses({ size: "md" })}>
              <span lang={example.language} className="font-original text-lg">
                {example.lemma}
              </span>
            </Link>
          </li>
        ))}
      </ul>
    </div>
  );
}

function LemmaView({ lemmaKey }: { lemmaKey: string }) {
  const { t } = useTranslation();
  const lemma = useGrammarLemma(lemmaKey);
  if (lemma.isPending) return <p className="text-sm text-fg-muted">{t("grammar.lemma.loading")}</p>;
  if (lemma.isError) {
    return lemma.error instanceof ApiError && lemma.error.status === 404 ? (
      <EmptyState>{t("grammar.lemma.notFound")}</EmptyState>
    ) : (
      <FormError message={t("grammar.lemma.loadFailed")} />
    );
  }
  const { group, sections = [], paradigmGroups = [] } = lemma.data;
  const rowCount = paradigmGroups.reduce((sum, family) => sum + family.rows.length, 0);
  return (
    <>
      <LemmaHeadCard group={group} />
      <ParadigmSections
        lemmaKey={lemmaKey}
        language={group.language}
        sections={sections}
        rowCount={rowCount}
        variants={group.variants}
      />
    </>
  );
}

/**
 * `/grammar` and `/grammar/:lemmaKey` (roadmap 0037.2f): lemma search with language chips and example lemmas, and for a
 * chosen lemma the header card, the paradigm tables (0037.3f) and the raw data rows behind their switch. The router
 * decodes the key (spaces, Greek, Hebrew).
 */
export function GrammarPage() {
  const { t } = useTranslation();
  const { lemmaKey } = useParams();
  return (
    <section className="grid w-full grid-cols-1 gap-4">
      <div className="grid max-w-3xl gap-1">
        <h1 className="text-2xl font-semibold">{t("grammar.title")}</h1>
        <p className="text-fg-muted">{t("grammar.intro")}</p>
      </div>
      <LemmaSearch />
      {lemmaKey ? <LemmaView key={lemmaKey} lemmaKey={lemmaKey} /> : <StartHint />}
    </section>
  );
}
