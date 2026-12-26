import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
import { StatTile } from "@/components/StatTile";
import { StatusBadge } from "@/components/StatusBadge";
import { StrongsGermanAgentFields } from "@/components/StrongsGermanAgentFields";
import { Switch } from "@/components/Switch";
import { TextField } from "@/components/TextField";
import { useAgentChoiceOf } from "@/lib/agent/choiceStore";
import { formatCost, formatTokens } from "@/lib/agent/format";
import { agentKeys, useAgentProfiles } from "@/lib/agent/queries";
import type { AgentRun } from "@/lib/agent/types";
import { ApiError, describeApiErrors } from "@/lib/api";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import {
  SPEAKER_RUN_SELECTIONS,
  type SpeakerCalibration,
  type SpeakerRunEstimate,
  type SpeakerRunRequest,
  type SpeakerRunSelection,
  type StartSpeakerRunRequest,
  speakerAiAgentChoice,
  speakerAiApi,
  speakerEstimateQuery,
} from "@/lib/speakerAi/api";
import { useDebouncedValue } from "@/lib/useDebouncedValue";
import { formatShare } from "./shared";

const TYPING_MS = 400;
const MAX_LIMIT = 2000;
const RANGE_FIELDS = ["fromChapter", "fromVerse", "toChapter", "toVerse"] as const;
type RangeField = (typeof RANGE_FIELDS)[number];

const whole = (text: string, min: number, max: number): number | null => {
  const value = Number(text);
  return text.trim() !== "" && Number.isInteger(value) && value >= min && value <= max
    ? value
    : null;
};

function CalibrationLine({ calibration }: { calibration?: SpeakerCalibration }) {
  const { t, i18n } = useTranslation();
  if (!calibration) return <p>{t("speakerReview.ai.calibration.none")}</p>;
  return (
    <p className="flex flex-wrap items-center gap-2">
      <span>
        {t(`speakerReview.ai.calibration.${calibration.passed ? "passed" : "failed"}`, {
          date: calibration.finishedAt
            ? new Date(calibration.finishedAt).toLocaleDateString(i18n.language)
            : "–",
          percent: formatShare(calibration.agreement, i18n.language),
        })}
      </span>
      <StatusBadge tone={calibration.passed ? "ok" : "warning"}>
        {t(`speakerReview.ai.calibration.${calibration.passed ? "badgePassed" : "badgeFailed"}`)}
      </StatusBadge>
    </p>
  );
}

function Estimate({ data }: { data: SpeakerRunEstimate }) {
  const { t, i18n } = useTranslation();
  const number = (value: number) => formatTokens(value, i18n.language);
  // the two warnings the dialog words itself; everything else (e.g. a key problem) is shown as sent
  const others = data.warnings.filter(
    (w) => !w.startsWith("The estimate is above a cap") && !w.startsWith("No prices configured"),
  );
  const caps = [
    data.maxTokens === undefined
      ? null
      : t("speakerReview.ai.estimate.maxTokens", { tokens: number(data.maxTokens) }),
    data.maxCostUsd === undefined ? null : formatCost(data.maxCostUsd, i18n.language),
  ].filter(Boolean);
  return (
    <div className="grid gap-2" data-testid="speaker-estimate">
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
        <StatTile title={t("speakerReview.ai.passages")} value={number(data.passages)} />
        <StatTile title={t("speakerReview.ai.estimate.words")} value={number(data.words)} />
        <StatTile title={t("speakerReview.ai.estimate.requests")} value={number(data.requests)} />
        <StatTile
          title={<span className="whitespace-normal">{t("speakerReview.ai.estimate.tokens")}</span>}
          value={number(data.estimatedInputTokens + data.estimatedOutputTokens)}
        />
        <StatTile
          title={<span className="whitespace-normal">{t("speakerReview.ai.estimate.cost")}</span>}
          value={
            data.estimatedCostUsd === undefined
              ? t("speakerReview.ai.estimate.noPrice")
              : formatCost(data.estimatedCostUsd, i18n.language)
          }
        />
      </div>
      {caps.length > 0 ? (
        <p className="text-fg-muted">
          {t("speakerReview.ai.estimate.caps", { caps: caps.join(" · ") })}
        </p>
      ) : null}
      {data.exceedsCap ? (
        <p className="font-medium">{t("speakerReview.ai.estimate.exceedsCap")}</p>
      ) : null}
      {others.map((warning) => (
        <p key={warning} className="break-words text-fg-muted">
          {warning}
        </p>
      ))}
    </div>
  );
}

/**
 * Draft, estimate and start of a `speaker-tag` run (roadmap 0041.8f); mounted only while open. A run starts only by
 * the button, and only with the estimate of exactly the shown inputs.
 */
export function SpeakerRunDialog({
  onClose,
  onStarted,
}: {
  onClose: () => void;
  onStarted: (runId: number) => void;
}) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const books = useBibleStructure().data;
  const choice = useAgentChoiceOf(speakerAiAgentChoice);
  const profiles = useAgentProfiles().data;
  const usable = profiles?.some((p) => p.name === choice.profile && p.usable) ?? false;
  const agent =
    usable && choice.profile
      ? { profile: choice.profile, ...(choice.model ? { model: choice.model } : {}) }
      : null;

  /** undefined until the user touches a field: then the calibration state decides. */
  const [picked, setPicked] = useState<SpeakerRunSelection>();
  const [book, setBook] = useState("");
  const [limitText, setLimitText] = useState("");
  const [askAgain, setAskAgain] = useState(false);
  const [range, setRange] = useState<Record<RangeField, string>>({
    fromChapter: "",
    fromVerse: "",
    toChapter: "",
    toVerse: "",
  });

  const probe = useQuery({
    ...speakerEstimateQuery(agent && { selection: "gaps", ...agent }),
    enabled: agent !== null && picked === undefined,
  });
  const selection: SpeakerRunSelection =
    picked ?? (probe.data?.calibrationNeeded ? "calibration" : "gaps");
  const deciding = agent !== null && picked === undefined && !probe.data && !probe.isError;
  const calibrating = selection === "calibration";
  const pin = () => setPicked((current) => current ?? selection);

  const limit = whole(limitText, 1, MAX_LIMIT);
  const limitValid = calibrating || limitText.trim() === "" || limit !== null;
  const from = [whole(range.fromChapter, 1, 999), whole(range.fromVerse, 0, 999)] as const;
  const to = [whole(range.toChapter, 1, 999), whole(range.toVerse, 0, 999)] as const;
  const rangeValid =
    selection !== "range" ||
    (book !== "" &&
      from[0] !== null &&
      from[1] !== null &&
      to[0] !== null &&
      to[1] !== null &&
      from[0] * 1000 + from[1] <= to[0] * 1000 + to[1]);

  const request: SpeakerRunRequest | null =
    agent && !deciding && limitValid && rangeValid
      ? {
          selection,
          ...agent,
          ...(!calibrating && book ? { bibleBookId: Number(book) } : {}),
          ...(!calibrating && limit !== null ? { limit } : {}),
          ...(!calibrating && askAgain ? { askAgain: true } : {}),
          ...(selection === "range"
            ? {
                fromChapter: from[0] as number,
                fromVerse: from[1] as number,
                toChapter: to[0] as number,
                toVerse: to[1] as number,
              }
            : {}),
        }
      : null;

  const typed = JSON.stringify([limitText, range]);
  const typing = useDebouncedValue(typed, TYPING_MS) !== typed;
  const estimate = useQuery({
    ...speakerEstimateQuery(request),
    enabled: request !== null && !typing,
  });
  const current = request !== null && !typing && !estimate.isFetching ? estimate.data : undefined;

  // the switch counts for one model and selection only
  const ignoreScope = `${choice.profile}|${choice.model}|${selection}`;
  const [ignoring, setIgnoring] = useState<string>();
  if (ignoring !== undefined && ignoring !== ignoreScope) setIgnoring(undefined);
  const ignore = ignoring === ignoreScope;

  const start = useMutation({
    mutationFn: (body: StartSpeakerRunRequest) => speakerAiApi.startRun(body),
    onSuccess: (run: AgentRun) => {
      queryClient.setQueryData(agentKeys.run(run.id), run);
      onStarted(run.id);
      void queryClient.invalidateQueries({ queryKey: agentKeys.runs });
      onClose();
    },
    onError: () => void estimate.refetch(),
  });
  // an error belongs to the inputs it was answered for
  const inputs = JSON.stringify([request, ignore]);
  const [failedFor, setFailedFor] = useState("");

  const needsSwitch = current?.calibrationNeeded === true;
  const ready = current !== undefined && (!needsSwitch || ignore) && !start.isPending;
  const startError = (error: Error) => {
    if (error instanceof ApiError) {
      if (error.status === 409) return t("speakerReview.ai.active");
      if (error.status === 404) return t("speakerReview.ai.estimate.nothing");
      if (error.body.includes("calibrationNeeded")) return t("speakerReview.ai.calibration.needed");
    }
    return describeApiErrors(error)[0] || t("speakerReview.ai.startFailed");
  };
  const estimateError = () => {
    const error = estimate.error;
    if (error instanceof ApiError && error.status === 404) {
      return t("speakerReview.ai.estimate.nothing");
    }
    return describeApiErrors(error)[0] || t("speakerReview.ai.estimate.failed");
  };
  const busy = start.isPending;

  return (
    <Dialog
      open
      onClose={onClose}
      title={t("speakerReview.ai.dialogTitle")}
      dismissible={!busy}
      footer={
        <>
          <Button
            variant="primary"
            size="sm"
            disabled={!ready}
            onClick={() => {
              if (!request || !ready) return;
              setFailedFor(inputs);
              start.mutate({ ...request, ...(needsSwitch ? { withoutCalibration: true } : {}) });
            }}
          >
            {busy ? t("agent.dialog.starting") : t("speakerReview.ai.submit")}
          </Button>
          <Button variant="ghost" size="sm" disabled={busy} onClick={onClose}>
            {t("speakerReview.cancel")}
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4 text-sm">
        <div className="flex flex-col items-start gap-3 sm:flex-row sm:flex-wrap sm:items-end">
          <Select
            label={t("speakerReview.ai.selection")}
            value={selection}
            disabled={busy || deciding}
            options={SPEAKER_RUN_SELECTIONS.map((value) => ({
              value,
              label: t(`speakerReview.ai.selections.${value}`),
            }))}
            onChange={(value) => setPicked(value as SpeakerRunSelection)}
          />
          {calibrating ? null : (
            <Select
              label={t("speakerReview.book")}
              value={book}
              disabled={busy}
              options={[
                {
                  value: "",
                  label: t(
                    selection === "range"
                      ? "speakerReview.ai.chooseBook"
                      : "speakerReview.allBooks",
                  ),
                },
                ...(books ?? []).map((b) => ({
                  value: String(b.id),
                  label: bookName(b, i18n.language),
                })),
              ]}
              onChange={(value) => {
                pin();
                setBook(value);
              }}
            />
          )}
        </div>
        {selection === "range" ? (
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            {RANGE_FIELDS.map((field) => (
              <TextField
                key={field}
                type="number"
                size="sm"
                min={field.endsWith("Verse") ? 0 : 1}
                max={999}
                disabled={busy}
                className="w-full"
                label={t(`agent.dialog.${field}`)}
                value={range[field]}
                onChange={(value) => setRange((old) => ({ ...old, [field]: value }))}
              />
            ))}
          </div>
        ) : null}
        {calibrating ? null : (
          <div className="flex flex-col items-start gap-3">
            <TextField
              type="number"
              size="sm"
              min={1}
              max={MAX_LIMIT}
              required={false}
              disabled={busy}
              invalid={!limitValid}
              label={t("speakerReview.ai.limit")}
              value={limitText}
              onChange={(value) => {
                pin();
                setLimitText(value);
              }}
            />
            <Switch
              checked={askAgain}
              disabled={busy}
              onCheckedChange={(checked) => {
                pin();
                setAskAgain(checked);
              }}
              className="text-left"
            >
              {t("speakerReview.ai.askAgain")}
            </Switch>
          </div>
        )}
        <StrongsGermanAgentFields disabled={busy} store={speakerAiAgentChoice} />
        {!agent ? null : !limitValid ? (
          <p className="text-fg-muted">{t("speakerReview.ai.limitInvalid", { max: MAX_LIMIT })}</p>
        ) : !rangeValid ? (
          <p className="text-fg-muted">{t("speakerReview.ai.rangeInvalid")}</p>
        ) : estimate.isError && !typing ? (
          <FormError message={estimateError()} />
        ) : current ? (
          <>
            <Estimate data={current} />
            <CalibrationLine calibration={current.calibration} />
          </>
        ) : (
          <p role="status" className="text-fg-muted">
            {t("agent.dialog.estimate.loading")}
          </p>
        )}
        {needsSwitch ? (
          <div className="flex flex-col items-start gap-2 rounded-md border border-border p-3">
            <p>{t("speakerReview.ai.calibration.why")}</p>
            <Switch
              checked={ignore}
              disabled={busy}
              onCheckedChange={(checked) => {
                pin();
                setIgnoring(checked ? ignoreScope : undefined);
              }}
              className="text-left"
            >
              {t("speakerReview.ai.calibration.ignore")}
            </Switch>
            <Button size="sm" disabled={busy} onClick={() => setPicked("calibration")}>
              {t("speakerReview.ai.calibration.first")}
            </Button>
          </div>
        ) : null}
        {start.error && failedFor === inputs ? (
          <FormError message={startError(start.error)} />
        ) : null}
      </div>
    </Dialog>
  );
}
