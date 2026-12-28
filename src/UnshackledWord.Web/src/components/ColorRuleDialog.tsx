import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { setActiveColorLayer, useActiveColorLayer } from "@/lib/colorLayers/choice";
import { useColorLayer, useColorLayers } from "@/lib/colorLayers/queries";
import { ColorRuleForm } from "./ColorRuleForm";
import { Dialog } from "./Dialog";
import { Select } from "./Select";
import { useToast } from "./Toast";

export interface ColorRuleDialogProps {
  /** The rule to change and its layer; without them the dialog makes a new rule. */
  layerId?: number;
  ruleId?: number;
  /** Strong's number a new rule starts with. */
  strongs?: string;
  onClose: () => void;
}

/**
 * `ColorRuleForm` as a dialog (roadmap 0044.8g). A new rule goes into one of the own layers, the one in use first; saving
 * it switches that layer on, so that it shows.
 */
export function ColorRuleDialog({ layerId, ruleId, strongs, onClose }: ColorRuleDialogProps) {
  const { t } = useTranslation();
  const toast = useToast();
  const active = useActiveColorLayer();
  const layers = useColorLayers();
  const own = layers.data?.filter((l) => l.mine) ?? [];
  const [chosen, setChosen] = useState(layerId);
  const id = chosen ?? own.find((l) => l.id === active)?.id ?? own[0]?.id;
  // the rules are only in the answer for one layer
  const layer = useColorLayer(id).data;
  const rule = layer?.bulkTags?.find((other) => other.id === ruleId);
  const ready = layer && (ruleId === undefined || rule);

  const saved = () => {
    if (ruleId === undefined && layer && layer.id !== active) {
      setActiveColorLayer(layer.id);
      toast.show(t("bible.colorTags.switchedOn", { name: layer.name }), "success");
    }
    onClose();
  };

  return (
    <Dialog
      open
      size="lg"
      title={t(
        ruleId === undefined ? "bible.colorTags.allOccurrences" : "colorLayers.rule.editTitle",
      )}
      onClose={onClose}
    >
      <div className="flex min-h-0 flex-col gap-4 overflow-y-auto p-4">
        {layers.isSuccess && own.length === 0 && (
          <Link to="/color-layers" className="text-accent underline">
            {t("bible.colorTags.create")}
          </Link>
        )}
        {ruleId === undefined && own.length > 0 && (
          <Select
            label={t("bible.colorTags.layer")}
            value={String(id ?? "")}
            options={own.map((l) => ({ value: String(l.id), label: l.name }))}
            onChange={(value) => setChosen(Number(value))}
          />
        )}
        {ready && (
          <ColorRuleForm
            key={layer.id}
            layer={layer}
            rule={rule}
            initialKeys={strongs ? [strongs] : undefined}
            onSaved={saved}
            onCancel={onClose}
            heading={false}
          />
        )}
      </div>
    </Dialog>
  );
}
