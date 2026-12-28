import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
import type { ColorStyle, ColorStyleTags, ColorStyleUsage } from "@/lib/colorLayers/types";

export interface DeleteColorStyleDialogProps {
  colorStyle: ColorStyle;
  usage: ColorStyleUsage;
  /** The other styles of the layer, which may take over. */
  others: readonly ColorStyle[];
  deleting: boolean;
  error: string;
  onDelete: (tags: ColorStyleTags) => void;
  onClose: () => void;
}

/** A style in use: its rules and tags move to another style or go with it. */
export function DeleteColorStyleDialog({
  colorStyle: style,
  usage,
  others,
  deleting,
  error,
  onDelete,
  onClose,
}: DeleteColorStyleDialogProps) {
  const { t } = useTranslation();
  const [target, setTarget] = useState(others[0]?.id);
  return (
    <Dialog
      open
      onClose={onClose}
      dismissible={!deleting}
      title={t("colorLayers.style.deleteTitle", { name: style.name })}
      footer={
        <>
          <Button disabled={deleting} onClick={() => onDelete({ withTags: true })}>
            {t("colorLayers.style.deleteAll")}
          </Button>
          <Button disabled={deleting} onClick={onClose}>
            {t("colorLayers.cancel")}
          </Button>
        </>
      }
    >
      <div className="flex flex-col items-start gap-4">
        <p>
          {t("colorLayers.style.usedBy", {
            rules: t("colorLayers.rules", { count: usage.bulkTagCount }),
            spans: t("colorLayers.spans", { count: usage.spanCount }),
          })}
        </p>
        {target !== undefined && (
          <div className="flex max-w-full flex-wrap items-center gap-3">
            <Select
              label={t("colorLayers.style.moveTo")}
              value={String(target)}
              onChange={(value) => setTarget(Number(value))}
              options={others.map(({ id, name }) => ({ value: String(id), label: name }))}
            />
            <Button
              variant="primary"
              disabled={deleting}
              onClick={() => onDelete({ moveTo: target })}
            >
              {t("colorLayers.style.moveAndDelete")}
            </Button>
          </div>
        )}
        <FormError message={error} />
      </div>
    </Dialog>
  );
}
