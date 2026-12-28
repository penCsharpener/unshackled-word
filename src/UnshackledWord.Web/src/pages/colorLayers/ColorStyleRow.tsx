import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ColorStyleSample } from "@/components/ColorStyleSample";
import type { ColorStyle } from "@/lib/colorLayers/types";

export interface ColorStyleRowProps {
  colorStyle: ColorStyle;
  isFirst: boolean;
  isLast: boolean;
  /** Only the creator gets the controls. */
  editable: boolean;
  onEdit: (id: number) => void;
  onMove: (id: number, by: -1 | 1) => void;
  onDelete: (id: number) => void;
}

/** One style in the order of the legend: its look, its meaning and how often it is used. */
export const ColorStyleRow = memo(function ColorStyleRow({
  colorStyle: style,
  isFirst,
  isLast,
  editable,
  onEdit,
  onMove,
  onDelete,
}: ColorStyleRowProps) {
  const { t } = useTranslation();
  const { id, name } = style;
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2 rounded-lg border border-border bg-surface p-4">
      <ColorStyleSample marks={style} />
      <div className="min-w-0 flex-1 basis-40">
        <h3 className="break-words font-medium">{name}</h3>
        <p className="text-sm text-fg-muted">
          {t("colorLayers.rules", { count: style.bulkTagCount })},{" "}
          {t("colorLayers.spans", { count: style.spanCount })}
        </p>
      </div>
      {editable && (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            variant="ghost"
            size="sm"
            disabled={isFirst}
            aria-label={t("colorLayers.style.moveUp", { name })}
            onClick={() => onMove(id, -1)}
          >
            <span aria-hidden="true">↑</span>
          </Button>
          <Button
            variant="ghost"
            size="sm"
            disabled={isLast}
            aria-label={t("colorLayers.style.moveDown", { name })}
            onClick={() => onMove(id, 1)}
          >
            <span aria-hidden="true">↓</span>
          </Button>
          <Button
            size="sm"
            aria-label={t("colorLayers.style.editNamed", { name })}
            onClick={() => onEdit(id)}
          >
            {t("colorLayers.edit")}
          </Button>
          <Button
            size="sm"
            aria-label={t("colorLayers.style.deleteNamed", { name })}
            onClick={() => onDelete(id)}
          >
            {t("colorLayers.delete")}
          </Button>
        </div>
      )}
    </div>
  );
});
