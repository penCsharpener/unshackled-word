import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { setActiveColorLayer, useActiveColorLayer } from "@/lib/colorLayers/choice";

/** Switches the layer on for the reader of this device, or says that it is on. */
export const ActivateColorLayer = memo(function ActivateColorLayer({
  layerId,
  name,
}: {
  layerId: number;
  name: string;
}) {
  const { t } = useTranslation();
  const active = useActiveColorLayer() === layerId;
  if (active) return <span className="text-sm text-fg-muted">✓ {t("colorLayers.active")}</span>;
  return (
    <Button
      variant="secondary"
      size="sm"
      aria-label={`${t("colorLayers.activate")}: ${name}`}
      onClick={() => setActiveColorLayer(layerId)}
    >
      {t("colorLayers.activate")}
    </Button>
  );
});
