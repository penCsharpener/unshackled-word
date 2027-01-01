import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";

/** A goal page without its goal (loading, not found, not allowed) with the way back to the goals. */
export function GoalNotice({
  missing = false,
  error,
  children,
}: {
  missing?: boolean;
  error?: unknown;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <Link to="/books?tab=goals" className="self-start text-accent underline">
        ← {t("studyGoals.title")}
      </Link>
      {children ??
        (missing ? (
          <h1 className="text-2xl font-semibold">{t("studyGoals.notFound")}</h1>
        ) : error ? (
          <FormError message={describeApiError(error, t("studyGoals.loadFailed"))} />
        ) : (
          <p className="text-fg-muted">{t("studyGoals.loading")}</p>
        ))}
    </section>
  );
}
