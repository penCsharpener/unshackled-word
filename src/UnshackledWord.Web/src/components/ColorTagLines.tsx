import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ColorStyle } from "@/lib/colorLayers/types";
import { Button } from "./Button";
import { ColorStylePicker } from "./ColorStylePicker";
import { ColorStyleSample } from "./ColorStyleSample";

export interface ColorTagLine {
  key: string;
  /** `s…` set by hand, `b…` found by a rule. */
  tagId: string;
  style: ColorStyle;
  /** Found by a rule: it colours all occurrences. */
  byRule: boolean;
}

/** What the creator of the layer can do with the tags set by hand. */
export interface ColorTagChanges {
  styles: readonly ColorStyle[];
  onStyle: (tagId: string, styleId: number) => void;
  onRemove: (tagId: string) => void;
  /** A rule: leave out what it colours at this word. */
  onExcept: (tagId: string) => void;
  onEditRule: (tagId: string) => void;
}

/** The colour tags of one word in its detail (roadmap 0044): one line each, so colours need not be told apart. */
export const ColorTagLines = memo(function ColorTagLines({
  lines,
  changes,
}: {
  lines: readonly ColorTagLine[];
  /** Only for an own layer. */
  changes?: ColorTagChanges;
}) {
  const { t } = useTranslation();
  const [changing, setChanging] = useState<string>();
  if (lines.length === 0) return null;
  return (
    <ul className="mt-1 flex flex-col gap-1">
      {lines.map(({ key, tagId, style, byRule }) => (
        <li key={key} className="flex flex-wrap items-center gap-2">
          <span className="text-sm text-fg-muted">{t("bible.colorTags.word")}</span>
          <ColorStyleSample marks={style} text={style.name} />
          {byRule && (
            <span className="text-sm text-fg-muted">{t("bible.colorTags.everywhere")}</span>
          )}
          {changes && byRule && (
            <>
              <Button variant="ghost" size="sm" onClick={() => changes.onExcept(tagId)}>
                {t("bible.colorTags.except")}
              </Button>
              <Button variant="ghost" size="sm" onClick={() => changes.onEditRule(tagId)}>
                {t("bible.colorTags.editRule")}
              </Button>
            </>
          )}
          {changes && !byRule && (
            <>
              <Button
                variant="ghost"
                size="sm"
                aria-expanded={changing === key}
                onClick={() => setChanging(changing === key ? undefined : key)}
              >
                {t("bible.colorTags.changeStyle")}
              </Button>
              <Button variant="ghost" size="sm" onClick={() => changes.onRemove(tagId)}>
                {t("bible.colorTags.remove")}
              </Button>
              {changing === key && (
                <span className="block w-full">
                  <ColorStylePicker
                    styles={changes.styles}
                    onStyle={(styleId) => {
                      setChanging(undefined);
                      changes.onStyle(tagId, styleId);
                    }}
                  />
                </span>
              )}
            </>
          )}
        </li>
      ))}
    </ul>
  );
});
