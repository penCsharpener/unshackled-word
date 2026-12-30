import { useQueries } from "@tanstack/react-query";
import { Fragment, memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ColorStyleSample } from "@/components/ColorStyleSample";
import { useColorGroups } from "@/lib/colorLayers/groups";
import { strongsQuery } from "@/lib/colorLayers/queries";
import type { ColorRule, ColorStyle } from "@/lib/colorLayers/types";

export interface ColorRuleRowProps {
  rule: ColorRule;
  /** Style of the rule; keep the object stable. */
  colorStyle?: ColorStyle;
  isFirst: boolean;
  isLast: boolean;
  /** Only the creator gets the controls. */
  editable: boolean;
  onEdit: (id: number) => void;
  onMove: (id: number, by: -1 | 1) => void;
  onDelete: (id: number) => void;
}

/** One rule in its order: what it names, its style, what it hits (roadmap 0044.8f). */
export const ColorRuleRow = memo(function ColorRuleRow({
  rule,
  colorStyle: style,
  isFirst,
  isLast,
  editable,
  onEdit,
  onMove,
  onDelete,
}: ColorRuleRowProps) {
  const { t } = useTranslation();
  const { id } = rule;
  const keys = [...rule.keys, ...rule.excludedKeys];
  const entries = useQueries({ queries: keys.map(strongsQuery) });
  // the number stands in until the lemma is there, and for good if the lexicon has none
  const lemmas = new Map(keys.map((key, index) => [key, entries[index]?.data?.lemma || key]));
  const classes = rule.wordClasses.map((wordClass) => t(`colorLayers.rule.classes.${wordClass}`));
  const allGroups = useColorGroups().data;
  const groups = rule.groupIds.flatMap(
    (groupId) => allGroups?.find((group) => group.id === groupId)?.name ?? [],
  );
  const labels = [...classes, ...groups];
  const name = [...labels, ...rule.keys.map((key) => lemmas.get(key))].join(", ");
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2 rounded-lg border border-border bg-surface p-4">
      {style && <ColorStyleSample marks={style} />}
      <div className="min-w-0 flex-1 basis-40">
        <h3 className="break-words font-medium">
          {labels.join(", ")}
          {labels.length > 0 && rule.keys.length > 0 && ", "}
          <Lemmas keys={rule.keys} lemmas={lemmas} />
        </h3>
        {rule.excludedKeys.length > 0 && (
          <p className="break-words text-sm">
            {t("colorLayers.rule.without", { keys: "" })}
            <Lemmas keys={rule.excludedKeys} lemmas={lemmas} />
          </p>
        )}
        <p className="text-sm text-fg-muted">
          {style?.name}, {t("colorLayers.rule.hitCount", { count: rule.hitCount })},{" "}
          {t("colorLayers.rule.exceptionCount", { count: rule.exceptionCount })}
        </p>
      </div>
      {editable && (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            variant="ghost"
            size="sm"
            disabled={isFirst}
            aria-label={t("colorLayers.rule.moveUp", { name })}
            onClick={() => onMove(id, -1)}
          >
            <span aria-hidden="true">↑</span>
          </Button>
          <Button
            variant="ghost"
            size="sm"
            disabled={isLast}
            aria-label={t("colorLayers.rule.moveDown", { name })}
            onClick={() => onMove(id, 1)}
          >
            <span aria-hidden="true">↓</span>
          </Button>
          <Button
            size="sm"
            aria-label={t("colorLayers.rule.editNamed", { name })}
            onClick={() => onEdit(id)}
          >
            {t("colorLayers.edit")}
          </Button>
          <Button
            size="sm"
            aria-label={t("colorLayers.rule.deleteNamed", { name })}
            onClick={() => onDelete(id)}
          >
            {t("colorLayers.delete")}
          </Button>
        </div>
      )}
    </div>
  );
});

/** The lemmas of the keys, each with its Strong's number as hover tip. */
function Lemmas({
  keys,
  lemmas,
}: {
  keys: readonly string[];
  lemmas: ReadonlyMap<string, string>;
}) {
  return keys.map((key, index) => (
    <Fragment key={key}>
      {index > 0 && ", "}
      <span title={key} className="font-original">
        {lemmas.get(key)}
      </span>
    </Fragment>
  ));
}
