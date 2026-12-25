import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { isbnMatches } from "@/lib/printLayouts/isbn";
import { usePrintLayouts } from "@/lib/printLayouts/queries";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { LayoutStateBadge } from "./printLayouts/LayoutStateBadge";
import { RecordedProgress, StateNote } from "./printLayouts/LayoutStatus";
import { MySuggestions } from "./printLayouts/MySuggestions";

/** Printed editions (`/print-layouts`, roadmap 0040.8f): everyone reads, signed-in users add one. */
export function PrintLayoutsPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  return (
    <section className="mx-auto flex w-full max-w-6xl flex-col gap-4 md:p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">{t("printLayouts.title")}</h1>
        {status === "authenticated" && (
          <Link to="/print-layouts/new" className={buttonClasses({ variant: "primary" })}>
            {t("printLayouts.new")}
          </Link>
        )}
      </div>
      <p className="text-fg-muted">{t("printLayouts.intro")}</p>
      <EditionSearch />
      {status === "authenticated" && <MySuggestions />}
    </section>
  );
}

/** The search by ISBN (kept in `?isbn=`) and the matching editions. */
function EditionSearch() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState(() => params.get("isbn") ?? "");
  const list = usePrintLayouts();

  const change = (value: string) => {
    setSearch(value);
    setParams(value ? { isbn: value } : {}, { replace: true, preventScrollReset: true });
  };
  const shown = list.data?.filter((layout) => isbnMatches(layout.isbns, search));

  return (
    <>
      <TextField
        type="search"
        required={false}
        size="sm"
        label={t("printLayouts.search")}
        value={search}
        onChange={change}
        inputMode="numeric"
        autoComplete="off"
        className="md:max-w-xs"
      />
      <FormError
        message={list.isError ? describeApiError(list.error, t("printLayouts.loadFailed")) : ""}
      />
      {list.isPending && <p className="text-sm text-fg-muted">{t("printLayouts.loading")}</p>}
      {shown && shown.length === 0 && (
        <EmptyState>
          {list.data?.length ? t("printLayouts.noMatch") : t("printLayouts.empty")}
        </EmptyState>
      )}
      {shown && shown.length > 0 && (
        <ul className="grid gap-3" aria-label={t("printLayouts.title")}>
          {shown.map((layout) => (
            <EditionRow key={layout.id} layout={layout} />
          ))}
        </ul>
      )}
    </>
  );
}

const EditionRow = memo(function EditionRow({ layout }: { layout: PrintLayout }) {
  const { t } = useTranslation();
  return (
    <li className="grid gap-3 rounded-lg border border-border bg-surface p-4 md:grid-cols-2">
      <div className="flex min-w-0 flex-col items-start gap-1">
        <h2 className="max-w-full break-words text-lg font-semibold">
          <Link to={`/print-layouts/${layout.id}`} className="text-accent hover:underline">
            {layout.name}
          </Link>
        </h2>
        <LayoutStateBadge state={layout.state} />
        <StateNote layout={layout} />
      </div>
      <div className="flex min-w-0 flex-col gap-1 text-sm">
        <p className="break-words tabular-nums">
          {layout.isbns.length > 0
            ? t("printLayouts.isbnList", { isbns: layout.isbns.join(", ") })
            : t("printLayouts.noIsbn")}
        </p>
        <p className="tabular-nums">
          {t("printLayouts.pageRange", { first: layout.firstPage, last: layout.lastPage })}
        </p>
        <RecordedProgress layout={layout} />
      </div>
    </li>
  );
});
