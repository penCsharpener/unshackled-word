import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { HeaderSlot } from "@/components/HeaderSlot";
import { Icon } from "@/components/Icon";
import type { ReaderLayout, ReaderSide } from "@/lib/bible/readerLayout";

export interface ColumnTogglesProps {
  layout: Pick<ReaderLayout, "left" | "right">;
  leftShown: boolean;
  rightShown: boolean;
  onToggle: (side: ReaderSide) => void;
}

/** The header buttons that hide a side column of the reader and show it again, in both views. */
export function ColumnToggles({ layout, leftShown, rightShown, onToggle }: ColumnTogglesProps) {
  const { t } = useTranslation();
  if (layout.left.length === 0 && layout.right.length === 0) return null;
  return (
    <HeaderSlot slot="tools">
      {layout.left.length > 0 && (
        <Button
          variant="ghost"
          size="sm"
          aria-pressed={leftShown}
          aria-label={t("bible.sidePanel.toggleLeft")}
          title={t("bible.sidePanel.toggleLeft")}
          onClick={() => onToggle("left")}
        >
          <Icon name="columnLeft" size="md" />
        </Button>
      )}
      {layout.right.length > 0 && (
        <Button
          variant="ghost"
          size="sm"
          aria-pressed={rightShown}
          aria-label={t("bible.sidePanel.toggleRight")}
          title={t("bible.sidePanel.toggleRight")}
          onClick={() => onToggle("right")}
        >
          <Icon name="columnRight" size="md" />
        </Button>
      )}
    </HeaderSlot>
  );
}
