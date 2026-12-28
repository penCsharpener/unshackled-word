import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { originalTextAttributes, useStrongsEquivalents } from "@/lib/bible/strongsStats";
import type { StrongsEquivalent } from "@/lib/bible/types";
import { normalizeStrongs } from "@/lib/bible/wordDetail";
import { RankedBarList, type RankedItem } from "./RankedBarList";

/** The word of the other language, a link to its own Strong's page. */
function EquivalentLink({
  item,
  language,
}: {
  item: StrongsEquivalent;
  language: "hebrew" | "greek";
}) {
  return (
    <Link
      to={`/bible/strongs/${normalizeStrongs(item.strongs) ?? item.strongs}`}
      className="text-accent underline"
    >
      {item.lemma ? (
        <span {...originalTextAttributes(language)} className="font-original text-lg">
          {item.lemma}
        </span>
      ) : (
        item.strongs
      )}
    </Link>
  );
}

function Gloss({ item }: { item: StrongsEquivalent }) {
  return (
    <>
      {item.gloss ? <span lang="en">{item.gloss}</span> : null}
      {item.gloss && item.lemma ? " · " : null}
      {item.lemma ? item.strongs : null}
    </>
  );
}

/**
 * Section of the Strong's page (roadmap 0043.6f): the Greek words the Septuagint has for a Hebrew number, or the Hebrew words a Greek
 * number stands for. Pairs that occur once are folded, because errors of the source gather there. Renders nothing without data.
 */
export function StrongsEquivalents({ strongs }: { strongs: string }) {
  const { t } = useTranslation();
  const { data } = useStrongsEquivalents(strongs);
  const { bars, once } = useMemo(() => {
    const items = data?.items ?? [];
    const total = items.reduce((sum, item) => sum + item.count, 0);
    const other = data?.language === "hebrew" ? "greek" : "hebrew";
    return {
      bars: items
        .filter((item) => item.count > 1)
        .map(
          (item): RankedItem => ({
            key: item.strongs,
            label: <EquivalentLink item={item} language={other} />,
            sub: <Gloss item={item} />,
            value: item.count,
            share: item.count / total,
          }),
        ),
      once: items.filter((item) => item.count === 1),
    };
  }, [data]);

  if (!data || data.items.length === 0) return null;
  const { language, occurrenceCount = 0, withoutResult = 0, withoutStrongs = 0 } = data;
  return (
    <section aria-labelledby="strongs-equivalents" className="mt-8 grid gap-3">
      <h2 id="strongs-equivalents" className="font-scripture text-2xl font-semibold">
        {t(`bible.strongs.equivalents.title.${language}`)}
      </h2>
      {bars.length > 0 ? (
        <RankedBarList title={t(`bible.strongs.equivalents.list.${language}`)} items={bars} />
      ) : null}
      {once.length > 0 ? (
        <details className="text-sm">
          <summary className="cursor-pointer text-fg-muted">
            {t(`bible.strongs.equivalents.${bars.length > 0 ? "once" : "onlyOnce"}`, {
              count: once.length,
            })}
          </summary>
          <ul className="mt-2 flex flex-wrap items-baseline gap-x-6 gap-y-1">
            {once.map((item) => (
              <li key={item.strongs}>
                <EquivalentLink item={item} language={language === "hebrew" ? "greek" : "hebrew"} />{" "}
                <span className="text-fg-muted">
                  <Gloss item={item} />
                </span>
              </li>
            ))}
          </ul>
        </details>
      ) : null}
      <div className="text-sm text-fg-muted">
        {withoutResult > 0 ? (
          <p>
            {t("bible.strongs.equivalents.withoutResult", {
              count: withoutResult,
              total: occurrenceCount,
            })}
          </p>
        ) : null}
        {withoutStrongs > 0 ? (
          <p>{t("bible.strongs.equivalents.withoutStrongs", { count: withoutStrongs })}</p>
        ) : null}
        <p className="text-xs">{t("bible.strongs.equivalents.source")}</p>
      </div>
    </section>
  );
}
