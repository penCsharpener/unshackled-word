import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useLocation, useNavigate, useParams } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Icon } from "@/components/Icon";
import { TextField } from "@/components/TextField";
import { ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { useBibleStructure } from "@/lib/bible/queries";
import { printLayoutProblem } from "@/lib/printLayouts/api";
import { printPageApi, printPageKey } from "@/lib/printLayouts/page";
import { usePrintLayout } from "@/lib/printLayouts/queries";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { retryUnlessRateLimited } from "@/lib/queryClient";
import { isTypingTarget, overlayOpen } from "@/lib/search/useSearchHotkey";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { PrintPageEditor, printPagePath } from "./printLayouts/PrintPageEditor";

const number = (param: string | undefined) =>
  param && /^\d{1,9}$/.test(param) ? Number(param) : undefined;

/** The number the user reads in their book: opens that page; `-` and `+` turn to the one before and after. Mounted anew per page. */
function PageNumber({ layout, page }: { layout: PrintLayout; page: number }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [draft, setDraft] = useState(String(page));
  const [refused, setRefused] = useState(false);
  const range = { first: layout.firstPage, last: layout.lastPage };
  const open = (value: number | undefined) => {
    if (value === undefined || value < layout.firstPage || value > layout.lastPage) {
      setRefused(true);
      return;
    }
    setRefused(false);
    if (value !== page) navigate(printPagePath(layout.id, value));
  };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    open(number(draft.trim()));
  };
  const exists = (to: number) => to >= layout.firstPage && to <= layout.lastPage;
  const keys = useStableCallbacks({
    down: (event: KeyboardEvent) => {
      const to = event.key === "+" ? page + 1 : event.key === "-" ? page - 1 : undefined;
      if (to === undefined || !exists(to) || event.repeat) return;
      if (event.altKey || event.ctrlKey || event.metaKey) return;
      if (isTypingTarget(event.target) || overlayOpen()) return;
      event.preventDefault();
      // whoever turns the page with a key goes on with the keys: the focus moves into the text
      navigate(printPagePath(layout.id, to), { state: { focusText: true } });
    },
  });
  useEffect(() => {
    window.addEventListener("keydown", keys.down);
    return () => window.removeEventListener("keydown", keys.down);
  }, [keys]);
  const step = (to: number, label: string, icon: "previous" | "next") => (
    <Button
      variant="ghost"
      size="sm"
      aria-label={label}
      title={label}
      aria-keyshortcuts={icon === "next" ? "Plus" : "-"}
      disabled={!exists(to)}
      onClick={() => open(to)}
    >
      <Icon name={icon} size="md" />
      <span aria-hidden="true" className="pointer-coarse:hidden">
        <kbd className="rounded-sm border border-border px-1 text-xs font-normal text-fg-muted">
          {icon === "next" ? "+" : "-"}
        </kbd>
      </span>
    </Button>
  );
  return (
    <div className="flex flex-col gap-1">
      <form noValidate onSubmit={submit} className="flex flex-wrap items-end gap-2">
        {step(page - 1, t("printPage.previousPage"), "previous")}
        <TextField
          label={t("printPage.pageField")}
          value={draft}
          onChange={setDraft}
          inputMode="numeric"
          size="sm"
          className="w-36"
          invalid={refused}
        />
        <Button size="sm" type="submit">
          {t("printPage.open")}
        </Button>
        {step(page + 1, t("printPage.nextPage"), "next")}
      </form>
      <FormError message={refused ? t("printPage.errors.pageOutOfRange", range) : ""} />
    </div>
  );
}

/** `/edit/print-layouts/:id/:page`: the editor "Seite erfassen", for every signed-in user. */
export function PrintPagePage() {
  const { t } = useTranslation();
  const params = useParams();
  const id = number(params.id);
  const page = number(params.page);
  const location = useLocation();
  const { status, user } = useAuth();
  const layout = usePrintLayout(status === "authenticated" ? id : undefined);
  const books = useBibleStructure();
  const query = useQuery({
    queryKey: printPageKey(id ?? 0, page ?? 0, user?.userId ?? null),
    queryFn: ({ signal }) => printPageApi.get(id as number, page as number, signal),
    enabled: status === "authenticated" && id !== undefined && page !== undefined,
    // the editor keeps what it was opened with; a later visit reads again
    gcTime: 0,
    staleTime: Number.POSITIVE_INFINITY,
    retry: (count, error) =>
      !(error instanceof ApiError && error.status < 500) && retryUnlessRateLimited(count, error),
  });

  const opened = location.state as { focusText?: boolean; start?: number } | null;

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;

  const missing =
    id === undefined ||
    page === undefined ||
    (layout.error instanceof ApiError && layout.error.status === 404);
  const problem = printLayoutProblem(query.error);
  const failed = layout.isError || query.isError || books.isError;

  const nav = layout.data && <PageNumber key={page} layout={layout.data} page={page as number} />;
  const editor = layout.data && query.data && books.data;

  return (
    <section className="mx-auto flex w-full flex-col gap-3 md:p-4">
      <title>{`${t("printPage.title")} – ${t("app.name")}`}</title>
      <Link
        to={id === undefined ? "/print-layouts" : `/print-layouts/${id}`}
        className="self-start text-sm text-accent hover:underline"
      >
        ‹ {layout.data?.name ?? t("printLayouts.back")}
      </Link>
      <h1 className="text-2xl font-semibold">{t("printPage.title")}</h1>
      {missing ? (
        <EmptyState>{t("printLayouts.errors.notFound")}</EmptyState>
      ) : layout.data?.state === "rejected" ? (
        <EmptyState>{t("printPage.errors.layoutRejected")}</EmptyState>
      ) : (
        <>
          {!editor && nav}
          {failed && (
            <div role="alert" className="flex flex-wrap items-center gap-3 text-sm">
              <p>
                {problem?.code === "pageOutOfRange" && layout.data
                  ? t("printPage.errors.pageOutOfRange", {
                      first: layout.data.firstPage,
                      last: layout.data.lastPage,
                    })
                  : problem?.code === "notFound"
                    ? t("printLayouts.errors.notFound")
                    : t("printPage.loadFailed")}
              </p>
              {!problem && (
                <Button
                  size="sm"
                  onClick={() => {
                    void layout.refetch();
                    void query.refetch();
                    void books.refetch();
                  }}
                >
                  {t("bible.retry")}
                </Button>
              )}
            </div>
          )}
          {layout.data && query.data && books.data ? (
            <PrintPageEditor
              key={`${id}-${page}`}
              layout={layout.data}
              initial={query.data}
              nav={nav}
              books={books.data}
              focusText={opened?.focusText}
              carried={opened?.start}
            />
          ) : (
            !failed && <p className="text-sm text-fg-muted">{t("printPage.loading")}</p>
          )}
        </>
      )}
    </section>
  );
}
