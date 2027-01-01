import { type ReactNode, useId } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./Button";
import { FormError } from "./FormError";

export interface DashboardCardProps {
  /** Small heading above the main line, also the accessible name of the card. */
  heading: string;
  /** Status of the card's own query: `pending` keeps the frame with a skeleton, `error` offers to try again. */
  status: "pending" | "error" | "success";
  onRetry: () => void;
  /** The one thing to read first, e.g. "24 Karten fällig"; left out by a card that is a list. */
  main?: ReactNode;
  /** Details below the main line, in small muted text. */
  children?: ReactNode;
  /** Button or link at the bottom; it lines up with the neighbours in a row. */
  action?: ReactNode;
}

/** Frame of a stat card of the dashboard (roadmap 0046): heading, main line, details, action, loading and error state. */
export function DashboardCard({
  heading,
  status,
  onRetry,
  main,
  children,
  action,
}: DashboardCardProps) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <section
      aria-labelledby={id}
      aria-busy={status === "pending"}
      className="flex min-w-0 flex-col gap-2 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id={id} className="text-sm text-fg-muted">
        {heading}
      </h2>
      {status === "pending" && (
        <>
          <span className="sr-only">{t("dashboard.cards.loading")}</span>
          {/* as tall as a main line, two details and a button, so that the page below stays in place */}
          <div aria-hidden="true" className="flex flex-1 flex-col gap-2">
            <span className="h-8 w-1/2 rounded-sm bg-border" />
            <span className="h-5 w-3/4 rounded-sm bg-surface-muted" />
            <span className="h-5 w-2/3 rounded-sm bg-surface-muted" />
            <span className="mt-auto h-10 w-28 rounded-md bg-surface-muted" />
          </div>
        </>
      )}
      {status === "error" && (
        <>
          <FormError message={t("dashboard.cards.error")} />
          <div className="mt-auto pt-1">
            <Button onClick={onRetry}>{t("bible.retry")}</Button>
          </div>
        </>
      )}
      {status === "success" && (
        <>
          {main && <p className="text-2xl font-semibold wrap-break-word">{main}</p>}
          {children && (
            <div className="flex min-w-0 flex-col gap-1 text-sm text-fg-muted">{children}</div>
          )}
          {action && <div className="mt-auto pt-1">{action}</div>}
        </>
      )}
    </section>
  );
}
