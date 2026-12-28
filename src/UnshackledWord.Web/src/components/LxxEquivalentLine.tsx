import { Fragment } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { lxxNumber } from "@/lib/bible/lxx";
import type { LxxEquivalents } from "@/lib/bible/types";
import { normalizeStrongs } from "@/lib/bible/wordDetail";

/**
 * The Septuagint words for one Hebrew word (roadmap 0043.4f): each a link to its Strong's page, the Rahlfs reference when it
 * differs from the verse, and where the match comes from. The caller renders it only when there is a certain equivalent.
 */
export function LxxEquivalentLine({ source, items }: LxxEquivalents) {
  const { t, i18n } = useTranslation();
  const refs = new Set(
    items.flatMap(({ ref, refDiffers }) =>
      ref && refDiffers ? lxxNumber(ref, i18n.language) : [],
    ),
  );
  return (
    <div className="mt-2">
      <p>
        <span className="text-sm text-fg-muted">{t("bible.wordDetail.lxx.label")}:</span>{" "}
        <span lang="grc" className="font-original text-lg">
          {items.map(({ greek, strongs }, i) => {
            const key = strongs && normalizeStrongs(strongs);
            return (
              // biome-ignore lint/suspicious/noArrayIndexKey: the words are static, in text order, and can repeat
              <Fragment key={i}>
                {i > 0 && " "}
                {key ? (
                  <Link to={`/bible/strongs/${key}`} className="text-accent underline">
                    {greek}
                  </Link>
                ) : (
                  greek
                )}
              </Fragment>
            );
          })}
        </span>
        {refs.size > 0 && (
          <span className="text-sm text-fg-muted">
            {" "}
            ({t("bible.wordDetail.lxx.ref", { ref: [...refs].join("; ") })})
          </span>
        )}
      </p>
      <p className="text-xs text-fg-muted">{t(`bible.wordDetail.lxx.source.${source}`)}</p>
    </div>
  );
}
