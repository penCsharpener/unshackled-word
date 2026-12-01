import { memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
import { StatusBadge } from "@/components/StatusBadge";
import { Switch } from "@/components/Switch";
import { TextField } from "@/components/TextField";
import { useAgentVerseExample } from "@/lib/agent/queries";
import type { AgentExampleResponse, AgentVerseExampleRequest } from "@/lib/agent/types";
import { describeApiError } from "@/lib/api";

const VERSIONS = ["greek-v2", "greek-v1", "hebrew-v2", "hebrew-v1"] as const;
const MODES = ["redo", "fill-open"] as const;
const COPIED_MS = 2000;

interface ExampleCopyBlockProps {
  label: string;
  text: string;
  copyLabel: string;
  copiedLabel: string;
  failedLabel: string;
}

/** One result block: heading, the exact text in a scrollable `pre` (no wrap, so the JSON stays exact) and a copy button. */
const ExampleCopyBlock = memo(function ExampleCopyBlock({
  label,
  text,
  copyLabel,
  copiedLabel,
  failedLabel,
}: ExampleCopyBlockProps) {
  const [state, setState] = useState<"idle" | "copied" | "failed">("idle");
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  useEffect(() => () => clearTimeout(timer.current), []);

  async function copy() {
    clearTimeout(timer.current);
    try {
      await navigator.clipboard.writeText(text);
      setState("copied");
      timer.current = setTimeout(() => setState("idle"), COPIED_MS);
    } catch {
      setState("failed");
    }
  }

  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">{label}</h3>
        <Button size="sm" aria-label={`${copyLabel}: ${label}`} onClick={copy}>
          {state === "copied" ? copiedLabel : copyLabel}
        </Button>
      </div>
      <section aria-label={label}>
        <pre className="max-h-96 overflow-auto whitespace-pre rounded-md border border-border bg-surface-muted p-3 font-mono text-xs">
          {text}
        </pre>
      </section>
      {state === "failed" ? <FormError message={failedLabel} /> : null}
    </div>
  );
});

/** Package note, warnings and the three blocks of one example; gets only the response, so typing in the form never re-renders it. */
const ExampleResult = memo(function ExampleResult({
  response,
}: {
  response: AgentExampleResponse;
}) {
  const { t } = useTranslation();
  const block = (key: "package" | "answer" | "markdown", text: string) => (
    <ExampleCopyBlock
      label={t(`maintainer.examples.${key}`)}
      text={text}
      copyLabel={t("maintainer.examples.copy")}
      copiedLabel={t("maintainer.examples.copied")}
      failedLabel={t("maintainer.examples.copyFailed")}
    />
  );
  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-muted">{t("maintainer.examples.packageNote")}</p>
      {response.warnings.length > 0 ? (
        <div className="flex flex-col gap-2">
          <div className="flex items-center gap-2">
            <h3 className="font-semibold">{t("maintainer.examples.warnings")}</h3>
            <StatusBadge tone="warning">{response.warnings.length}</StatusBadge>
          </div>
          <ul className="list-disc ps-5 text-sm">
            {response.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
          <p className="text-xs text-fg-muted">{t("maintainer.examples.warningsNote")}</p>
        </div>
      ) : null}
      {block("package", response.packageJson)}
      {block("answer", response.answerJson)}
      {block("markdown", response.markdown)}
    </div>
  );
});

/**
 * Maintainer tab "KI-Beispiele": the package and answer of a confirmed verse plus the Markdown block for `assets/agent-prompts`.
 * The form state lives here; a submit copies it into `submitted`, which drives the query.
 */
export function AgentExampleSection() {
  const { t } = useTranslation();
  const [reference, setReference] = useState("");
  const [promptVersion, setPromptVersion] = useState("");
  const [mode, setMode] = useState<AgentVerseExampleRequest["mode"]>("redo");
  const [number, setNumber] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [submitted, setSubmitted] = useState<AgentVerseExampleRequest | null>(null);
  const example = useAgentVerseExample(submitted);

  function submit() {
    const next = { ref: reference.trim(), promptVersion, mode, confirmed, number: number.trim() };
    if (submitted && JSON.stringify(submitted) === JSON.stringify(next)) void example.refetch();
    else setSubmitted(next);
  }

  const loading = example.isFetching;
  return (
    <div className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">{t("maintainer.examples.title")}</h2>
      <p className="text-fg-muted">{t("maintainer.examples.intro")}</p>
      <form
        className="flex flex-wrap items-end gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          submit();
        }}
      >
        <TextField
          label={t("maintainer.examples.reference")}
          placeholder={t("maintainer.examples.referencePlaceholder")}
          value={reference}
          onChange={setReference}
          maxLength={50}
        />
        <Select
          label={t("maintainer.examples.promptVersion")}
          value={promptVersion}
          onChange={setPromptVersion}
          options={[
            { value: "", label: t("maintainer.examples.promptAuto") },
            ...VERSIONS.map((value) => ({ value, label: value })),
          ]}
        />
        <Select
          label={t("maintainer.examples.mode")}
          value={mode}
          onChange={(value) => setMode(value as AgentVerseExampleRequest["mode"])}
          options={MODES.map((value) => ({
            value,
            label: t(`maintainer.examples.modes.${value}`),
          }))}
        />
        <TextField
          label={t("maintainer.examples.number")}
          value={number}
          onChange={setNumber}
          inputMode="numeric"
          required={false}
          maxLength={2}
        />
        <Switch checked={confirmed} onCheckedChange={setConfirmed}>
          {t("maintainer.examples.confirmed")}
        </Switch>
        <Button type="submit" variant="primary" disabled={loading || !reference.trim()}>
          {loading ? t("maintainer.examples.generating") : t("maintainer.examples.generate")}
        </Button>
      </form>
      {example.isError ? (
        <FormError message={describeApiError(example.error, t("maintainer.examples.failed"))} />
      ) : null}
      {example.data ? (
        <ExampleResult response={example.data} />
      ) : submitted === null ? (
        <EmptyState>{t("maintainer.examples.empty")}</EmptyState>
      ) : null}
    </div>
  );
}
