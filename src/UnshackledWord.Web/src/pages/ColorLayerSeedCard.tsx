import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ApiError, describeApiError } from "@/lib/api";
import { colorLayerKeys } from "@/lib/colorLayers/api";
import { colorGroupKeys } from "@/lib/colorLayers/groups";
import { useColorLayers } from "@/lib/colorLayers/queries";
import {
  fetchColorLayerSeedImportPreview,
  useStartColorLayerSeedJob,
} from "@/lib/maintainer/colorLayerSeedJobs";
import { useSeedStatus } from "@/lib/maintainer/seedJobs";

const PREVIEW_COUNTS = ["inserted", "updated", "unchanged", "conflicts", "skipped"] as const;

/**
 * Card "Farbebenen" (roadmap 0044.11f), in "Wartung" and "Importe": export of the layers picked on their pages, and import
 * of `assets/seed/color-layers` after a dry run. Name and description of every exported layer are shown once more, because
 * they are free text and may hold personal data. Both reports show in the page's job panel.
 */
export function ColorLayerSeedCard() {
  const { t } = useTranslation();
  const client = useQueryClient();
  const start = useStartColorLayerSeedJob();
  const status = useSeedStatus(true).data;
  const job = status?.job;
  const blocked = job?.status === "running" || start.isPending || Boolean(status?.assetsProblem);
  // fetched again after every finished job of this kind (import and export change what it counts)
  const finished = job?.kind === "color-layers" && job.status === "succeeded" ? job.id : null;
  const preview = useQuery({
    queryKey: ["maintainer", "colorLayerSeedPreview", finished],
    queryFn: ({ signal }) => fetchColorLayerSeedImportPreview(signal),
    retry: false,
  });
  // an import changes the layers and word groups everybody sees
  useEffect(() => {
    if (finished === null) return;
    void client.invalidateQueries({ queryKey: colorLayerKeys.all });
    // removed, not marked: the form of a group must not start from the old words
    client.removeQueries({ queryKey: colorGroupKeys.all });
  }, [finished, client]);

  const layers = useColorLayers();
  const exported = layers.data?.filter((layer) => layer.inSeed && !layer.hidden);
  const report = preview.data;
  const counts = Object.fromEntries(
    PREVIEW_COUNTS.map((name) => [name, report?.counts[name] ?? 0]),
  ) as Record<(typeof PREVIEW_COUNTS)[number], number>;
  // only there when the files hold word groups
  const groups = report?.counts.groups;
  const empty = groups === undefined && Object.values(counts).every((value) => value === 0);
  const error = start.error;
  const message = !error
    ? ""
    : error instanceof ApiError && error.status === 409
      ? t("maintainer.seedJobs.busy")
      : describeApiError(error, t("imports.colorLayers.startFailed"));

  return (
    <section
      aria-labelledby="color-layer-seed-card-title"
      className="flex flex-col gap-2 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="color-layer-seed-card-title" className="text-lg font-semibold">
        {t("imports.colorLayers.title")}
      </h2>
      <p>{t("imports.colorLayers.what")}</p>
      <p className="text-sm text-fg-muted">{t("imports.colorLayers.rules")}</p>
      {layers.isError ? (
        <FormError message={describeApiError(layers.error, t("colorLayers.loadFailed"))} />
      ) : exported && exported.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("imports.colorLayers.nonePicked")}</p>
      ) : exported ? (
        <div className="flex flex-col gap-1 text-sm">
          <p className="font-medium">{t("imports.colorLayers.picked")}</p>
          <ul className="flex flex-col gap-1">
            {exported.map((layer) => (
              <li key={layer.id} className="break-words">
                <Link to={`/color-layers/${layer.id}`} className="text-accent hover:underline">
                  {layer.name}
                </Link>
                {layer.description && <span className="text-fg-muted"> · {layer.description}</span>}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {preview.isError ? (
        <p className="text-sm text-fg-muted">{t("imports.colorLayers.previewFailed")}</p>
      ) : report?.skipped && report.reason !== "no-seed" ? (
        <p role="status" className="text-sm text-fg-muted">
          {t(`maintainer.seedJobs.skip.${report.reason}`, { defaultValue: report.reason })}
        </p>
      ) : report && (report.skipped || empty) ? (
        <p role="status" className="text-sm text-fg-muted">
          {t("imports.colorLayers.noSeed")}
        </p>
      ) : report ? (
        <p role="status" className="text-sm font-medium">
          {t("imports.colorLayers.preview", counts)}
          {groups !== undefined && ` ${t("imports.colorLayers.previewGroups", { count: groups })}`}
        </p>
      ) : null}
      <FormError message={message} />
      <div className="flex flex-wrap gap-2 pt-1">
        <Button variant="primary" disabled={blocked} onClick={() => start.mutate("import")}>
          {t("imports.colorLayers.import")}
        </Button>
        <Button variant="secondary" disabled={blocked} onClick={() => start.mutate("export")}>
          {t("imports.colorLayers.export")}
        </Button>
      </div>
    </section>
  );
}
