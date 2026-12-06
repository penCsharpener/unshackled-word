import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatusBadge } from "@/components/StatusBadge";
import { ApiError } from "@/lib/api";
import {
  type CompositionSyncStatus,
  getCompositionSyncStatus,
  startCompositionSync,
} from "@/lib/composition/vocabSyncApi";
import { formatStamp } from "@/lib/format";
import { SeedJobResultView } from "./SeedJobResultView";

const POLL_MS = 1000;
const statusKey = ["maintainer", "composition", "vocab-sync"] as const;

/** Job card of the tab "Wortbildung" (roadmap 0034.10f): vocab roots to composition links, with a preview and the state of the last job. */
export function CompositionVocabSyncCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const number = (value: number) => value.toLocaleString(i18n.language);

  const status = useQuery({
    queryKey: statusKey,
    queryFn: ({ signal }) => getCompositionSyncStatus(signal),
    refetchInterval: (query) => (query.state.data?.job?.status === "running" ? POLL_MS : false),
  });
  const start = useMutation({
    mutationFn: startCompositionSync,
    onSuccess: (job) => {
      queryClient.setQueryData<CompositionSyncStatus>(statusKey, { job });
      return queryClient.invalidateQueries({ queryKey: statusKey });
    },
  });

  const job = status.data?.job;
  const running = job?.status === "running" || start.isPending;
  const step = job?.status === "succeeded" ? job.result?.steps[0] : undefined;
  const preview = step?.action === "vocabSyncPreview";
  const written = (step?.counts.inserted ?? 0) + (step?.counts.replaced ?? 0);

  const messages = [
    status.isError ? t("maintainer.composition.vocabSync.loadFailed") : null,
    start.error instanceof ApiError && start.error.status === 409
      ? t("maintainer.composition.vocabSync.conflict")
      : start.error
        ? t("maintainer.composition.vocabSync.startFailed")
        : null,
    job?.status === "failed"
      ? `${t("maintainer.composition.vocabSync.failed")} ${job.error ?? ""}`
      : null,
  ].filter((message): message is string => message !== null);

  return (
    <li className="grid gap-3 py-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="grid max-w-prose gap-1">
          <span className="font-medium">{t("maintainer.composition.vocabSync.title")}</span>
          <span className="text-sm text-fg-muted">
            {t("maintainer.composition.vocabSync.intro")}
          </span>
          <span className="text-sm text-fg-muted tabular-nums">
            {step && job?.finishedAt
              ? t(
                  preview
                    ? "maintainer.composition.vocabSync.lastPreview"
                    : "maintainer.composition.vocabSync.last",
                  {
                    time: formatStamp(job.finishedAt, i18n.language),
                    written: number(written),
                    proposed: number(step.counts.proposed ?? 0),
                    skipped: number(step.counts.skipped ?? 0),
                  },
                )
              : t("maintainer.composition.vocabSync.never")}
          </span>
        </div>
        <div className="flex items-center gap-2">
          {running ? (
            <StatusBadge tone="info">{t("maintainer.composition.vocabSync.running")}</StatusBadge>
          ) : null}
          <Button
            variant="secondary"
            size="sm"
            disabled={running}
            onClick={() => start.mutate(true)}
          >
            {t("maintainer.composition.vocabSync.preview")}
          </Button>
          <Button
            variant="secondary"
            size="sm"
            disabled={running}
            onClick={() => start.mutate(false)}
          >
            {t("maintainer.composition.vocabSync.start")}
          </Button>
        </div>
      </div>
      <FormError message={messages.join(" ")} />
      {job?.status === "succeeded" ? <SeedJobResultView job={job} /> : null}
    </li>
  );
}
