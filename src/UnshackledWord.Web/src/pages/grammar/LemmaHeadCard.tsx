import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { StatusBadge } from "@/components/StatusBadge";
import type { GrammarLemmaGroup } from "@/lib/grammar/types";

function Count({ label, value }: { label: string; value: number }) {
  return (
    <span>
      {label} <b>{value.toLocaleString()}</b>
    </span>
  );
}

/** Header card of `/grammar/:lemmaKey`: lemma, transliteration, gloss, Strong's chips, counts, link to the Strong's page. */
export function LemmaHeadCard({ group }: { group: GrammarLemmaGroup }) {
  const { t } = useTranslation();
  const greek = group.language === "grc";
  const partOfSpeech = group.partOfSpeech
    ? t(`bible.grammar.partOfSpeech.${group.partOfSpeech}`, { defaultValue: group.partOfSpeech })
    : "";
  const strongs = group.variants.length > 0 ? group.variants : [group.baseStrongs];
  return (
    <section className="flex flex-wrap items-start justify-between gap-4 rounded-lg border border-border bg-surface p-4">
      <div className="grid gap-1">
        <h1 lang={group.language} className="font-original text-3xl">
          {group.lemma}
        </h1>
        <p className="text-fg-muted">
          {[group.transliteration, group.gloss, partOfSpeech].filter(Boolean).join(" · ")}
        </p>
        <ul className="mt-1 flex flex-wrap gap-2 text-sm">
          {strongs.map((key) => (
            <li key={key}>
              <StatusBadge tone="neutral">{key}</StatusBadge>
            </li>
          ))}
        </ul>
      </div>
      <div className="grid gap-2 text-sm">
        <div className="flex flex-wrap gap-x-4 gap-y-1">
          {greek ? (
            <>
              <Count label={t("grammar.lemma.counts.nt")} value={group.countNt} />
              <Count
                label={t("grammar.lemma.counts.lxxConfirmed")}
                value={group.countLxxConfirmed}
              />
              <Count label={t("grammar.lemma.counts.lxxProposed")} value={group.countLxxProposed} />
            </>
          ) : (
            <Count label={t("grammar.lemma.counts.ot")} value={group.countOt} />
          )}
        </div>
        <Link
          to={`/bible/strongs/${encodeURIComponent(group.baseStrongs)}`}
          className="text-accent underline"
        >
          {t("grammar.lemma.strongsPage")}
        </Link>
      </div>
    </section>
  );
}
