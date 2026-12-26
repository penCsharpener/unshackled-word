import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ApiError, describeApiError } from "@/lib/api";
import { useSeedStatus } from "@/lib/maintainer/seedJobs";
import {
  fetchSpeakerTagSeedImportPreview,
  useStartSpeakerTagSeedJob,
} from "@/lib/maintainer/speakerSeedJobs";

const PREVIEW_COUNTS = [
  "inserted",
  "updated",
  "unchanged",
  "kept",
  "skipped",
  "proposalsInserted",
  "proposalsKept",
  "itemsInserted",
  "itemsUpdated",
  "itemsUnchanged",
  "itemsKept",
  "speakersInserted",
] as const;

/**
 * Card "Wer spricht" (roadmap 0041.9f): imports the own speaker layer of `assets/seed/speakers` after a dry run that says what would
 * change (local decisions stay); export writes the files. Both reports show in the page's job panel.
 */
export function SpeakerTagSeedCard({ blocked }: { blocked: boolean }) {
  const { t } = useTranslation();
  const start = useStartSpeakerTagSeedJob();
  const job = useSeedStatus(true).data?.job;
  // fetched again after every finished job of this kind (import and export change what it counts)
  const finished = job?.kind === "speaker-tags" && job.status === "succeeded" ? job.id : null;
  const preview = useQuery({
    queryKey: ["maintainer", "speakerTagSeedPreview", finished],
    queryFn: ({ signal }) => fetchSpeakerTagSeedImportPreview(signal),
    retry: false,
  });
  const report = preview.data;
  const counts = Object.fromEntries(
    PREVIEW_COUNTS.map((name) => [name, report?.counts[name] ?? 0]),
  ) as Record<(typeof PREVIEW_COUNTS)[number], number>;
  const empty = Object.values(counts).every((value) => value === 0);
  const error = start.error;
  const message = !error
    ? ""
    : error instanceof ApiError && error.status === 409
      ? t("maintainer.seedJobs.busy")
      : describeApiError(error, t("imports.speakerTags.startFailed"));

  return (
    <section
      aria-labelledby="speaker-tag-seed-card-title"
      className="flex flex-col gap-2 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="speaker-tag-seed-card-title" className="text-lg font-semibold">
        {t("imports.speakerTags.title")}
      </h2>
      <p>{t("imports.speakerTags.what")}</p>
      <p className="text-sm text-fg-muted">{t("imports.speakerTags.rules")}</p>
      {preview.isError ? (
        <p className="text-sm text-fg-muted">{t("imports.speakerTags.previewFailed")}</p>
      ) : report?.skipped && report.reason !== "no-seed" ? (
        <p role="status" className="text-sm text-fg-muted">
          {t(`maintainer.seedJobs.skip.${report.reason}`, { defaultValue: report.reason })}
        </p>
      ) : report && (report.skipped || empty) ? (
        <p role="status" className="text-sm text-fg-muted">
          {t("imports.speakerTags.noSeed")}
        </p>
      ) : report ? (
        <p role="status" className="text-sm font-medium">
          {t("imports.speakerTags.preview", counts)}
        </p>
      ) : null}
      <FormError message={message} />
      <div className="flex flex-wrap gap-2 pt-1">
        <Button variant="primary" disabled={blocked} onClick={() => start.mutate("import")}>
          {t("imports.speakerTags.import")}
        </Button>
        <Button variant="secondary" disabled={blocked} onClick={() => start.mutate("export")}>
          {t("imports.speakerTags.export")}
        </Button>
      </div>
    </section>
  );
}
