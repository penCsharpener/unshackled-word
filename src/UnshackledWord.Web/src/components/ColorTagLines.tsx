import { memo } from "react";
import { useTranslation } from "react-i18next";
import type { ColorStyle } from "@/lib/colorLayers/types";
import { ColorStyleSample } from "./ColorStyleSample";

export interface ColorTagLine {
  key: string;
  style: ColorStyle;
  /** Found by a rule: it colours all occurrences. */
  byRule: boolean;
}

/** The colour tags of one word in its detail (roadmap 0044): one line each, so colours need not be told apart. */
export const ColorTagLines = memo(function ColorTagLines({
  lines,
}: {
  lines: readonly ColorTagLine[];
}) {
  const { t } = useTranslation();
  if (lines.length === 0) return null;
  return (
    <ul className="mt-1 flex flex-col gap-1">
      {lines.map(({ key, style, byRule }) => (
        <li key={key} className="flex flex-wrap items-center gap-2">
          <span className="text-sm text-fg-muted">{t("bible.colorTags.word")}</span>
          <ColorStyleSample marks={style} text={style.name} />
          {byRule && (
            <span className="text-sm text-fg-muted">{t("bible.colorTags.everywhere")}</span>
          )}
        </li>
      ))}
    </ul>
  );
});
