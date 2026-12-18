import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ApiError, describeApiError } from "@/lib/api";
import { useGrammarFormsStatus, useStartGrammarFormsRebuild } from "@/lib/maintainer/grammarForms";

/**
 * Card "Grammatikformen" on the imports page (roadmap 0037.1f): last rebuild run, group count, rows per corpus and the button that starts
 * the rebuild of the derived forms tables. The status polls while a rebuild runs.
 */
export function GrammarFormsSection({ blocked }: { blocked: boolean }) {
  const { t, i18n } = useTranslation();
  const status = useGrammarFormsStatus(true).data;
  const start = useStartGrammarFormsRebuild();
  const date = new Intl.DateTimeFormat(i18n.language, { dateStyle: "short", timeStyle: "short" });
  const last = status?.runs[0];
  const running = Boolean(status?.running) || start.isPending;

  const error = start.error;
  const message = !error
    ? ""
    : error instanceof ApiError && error.status === 409
      ? t("maintainer.seedJobs.busy")
      : describeApiError(error, t("imports.grammarForms.startFailed"));

  return (
    <section
      aria-labelledby="grammar-forms-card-title"
      className="flex flex-col gap-2 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="grammar-forms-card-title" className="text-lg font-semibold">
        {t("imports.grammarForms.title")}
      </h2>
      <p>{t("imports.grammarForms.what")}</p>
      <h3 className="text-sm font-semibold">{t("imports.grammarForms.lastRun")}</h3>
      {last ? (
        <ul className="flex flex-col gap-1 text-sm">
          <li>
            {t(`imports.grammarForms.runStatus.${last.status}`)}
            {last.error ? <span className="font-medium text-accent"> – {last.error}</span> : null}
          </li>
          <li>
            {t("imports.grammarForms.startedAt", { date: date.format(new Date(last.startedAt)) })}
          </li>
          {last.finishedAt ? (
            <li>
              {t("imports.grammarForms.finishedAt", {
                date: date.format(new Date(last.finishedAt)),
              })}
            </li>
          ) : null}
          {last.skipped !== undefined ? (
            <li>{t("imports.grammarForms.skipped", { count: last.skipped })}</li>
          ) : null}
        </ul>
      ) : (
        <p className="text-sm text-fg-muted">{t("imports.grammarForms.noRun")}</p>
      )}
      <p className="text-sm">{t("imports.grammarForms.groups", { count: status?.groups ?? 0 })}</p>
      <h3 className="text-sm font-semibold">{t("imports.grammarForms.rowsTitle")}</h3>
      {status && status.corpora.length > 0 ? (
        <ul className="flex flex-col gap-1 text-sm">
          {status.corpora.map((entry) => (
            <li key={`${entry.corpus}-${entry.status}`}>
              {t(`imports.grammarForms.corpus.${entry.corpus}`)} (
              {t(`imports.grammarForms.status.${entry.status}`)}): {entry.rows}
            </li>
          ))}
        </ul>
      ) : (
        <p className="text-sm text-fg-muted">{t("imports.grammarForms.noRows")}</p>
      )}
      {running ? (
        <p role="status" className="text-sm font-medium text-accent">
          {t("imports.grammarForms.running")}
        </p>
      ) : null}
      <FormError message={message} />
      <div className="flex flex-wrap gap-2 pt-1">
        <Button variant="primary" disabled={blocked || running} onClick={() => start.mutate()}>
          {t("imports.grammarForms.rebuild")}
        </Button>
      </div>
    </section>
  );
}
