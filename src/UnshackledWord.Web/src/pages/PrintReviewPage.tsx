import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { useBibleStructure } from "@/lib/bible/queries";
import { printLayoutProblem } from "@/lib/printLayouts/api";
import {
  type Decision,
  proposalKeys,
  REVIEW_PAGE_SIZE,
  type ReviewEditionItem,
  type ReviewPageItem,
  refreshPrintViews,
  reviewApi,
} from "@/lib/printLayouts/review";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { EditionSuggestion } from "./printLayouts/review/EditionSuggestion";
import { PageSuggestion } from "./printLayouts/review/PageSuggestion";
import { RejectDialog } from "./printLayouts/review/RejectDialog";

const CODES = ["stale", "notPending", "layoutNotAccepted", "layoutRejected", "reason", "notFound"];

/** The sentence for a refused decision: the code of the API, a page rule, else the status. */
function decisionError(t: TFunction, error: unknown): string {
  const problem = printLayoutProblem(error);
  if (!problem) return describeApiError(error, t("printReview.actionError"));
  if (CODES.includes(problem.code)) return t(`printReview.errors.${problem.code}`);
  return t("printReview.problem");
}

/** `/edit/print-layouts` (Admin/Maintainer, roadmap 0040.12f): proposed editions and page suggestions. */
export function PrintReviewPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return (
    <section className="mx-auto flex w-full max-w-6xl flex-col gap-4 md:p-4">
      <title>{`${t("printReview.title")} – ${t("app.name")}`}</title>
      <h1 className="text-2xl font-semibold">{t("printReview.title")}</h1>
      {hasWriteRole(user) ? (
        <Review />
      ) : (
        <p role="alert" className="text-fg-muted">
          {t("admin.forbidden")}
        </p>
      )}
    </section>
  );
}

function Review() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const review = useQuery({
    queryKey: proposalKeys.review(user?.userId ?? null, page),
    queryFn: ({ signal }) => reviewApi.list(page, signal),
  });
  const books = useBibleStructure();
  const [rejecting, setRejecting] = useState<{ target: Decision["target"]; id: number }>();
  const [confirmStale, setConfirmStale] = useState<number>();
  const decide = useMutation({
    mutationFn: reviewApi.decide,
    onSuccess: () => setRejecting(undefined),
    onError: () => setRejecting(undefined),
    // also after a refusal: the list shows what is true now
    onSettled: () => {
      setConfirmStale(undefined);
      return refreshPrintViews(queryClient);
    },
  });
  const run = decide.mutate;
  const actions = useStableCallbacks({
    acceptPage: (item: ReviewPageItem) => {
      // a stale one is applied only after a second step
      if (item.stale) setConfirmStale(item.id);
      else run({ target: "page", id: item.id, kind: "accept" });
    },
    rejectPage: (item: ReviewPageItem) => setRejecting({ target: "page", id: item.id }),
    acceptEdition: (item: ReviewEditionItem) =>
      run({ target: "edition", id: item.printLayout.id, kind: "accept" }),
    rejectEdition: (item: ReviewEditionItem) =>
      setRejecting({ target: "edition", id: item.printLayout.id }),
  });

  const data = review.data;
  // the last suggestion of the last list page was decided
  if (data && data.pages.length === 0 && data.total > 0 && page > 1) {
    setPage(pageCountOf(data.total, REVIEW_PAGE_SIZE));
  }
  const busy = decide.isPending;

  return (
    <>
      <p className="text-sm text-fg-muted">{t("printReview.intro")}</p>
      <FormError message={review.isError || books.isError ? t("printReview.loadError") : ""} />
      <FormError message={decide.isError ? decisionError(t, decide.error) : ""} />
      {decide.isSuccess && (
        <p role="status" className="text-sm text-fg-muted">
          {t(`printReview.done.${decide.variables.kind}`)}
        </p>
      )}
      {review.isPending && <p className="text-sm text-fg-muted">{t("printPage.loading")}</p>}
      {data && data.editions.length === 0 && data.total === 0 && (
        <EmptyState>{t("printReview.empty")}</EmptyState>
      )}
      {data && data.editions.length > 0 && (
        <section aria-label={t("printReview.editions")} className="flex flex-col gap-2">
          <h2 className="text-lg font-semibold">{t("printReview.editions")}</h2>
          <ul className="grid gap-3">
            {data.editions.map((item) => (
              <EditionSuggestion
                key={item.printLayout.id}
                item={item}
                busy={busy}
                onAccept={actions.acceptEdition}
                onReject={actions.rejectEdition}
              />
            ))}
          </ul>
        </section>
      )}
      {data && data.total > 0 && books.data && (
        <section aria-label={t("printReview.pages")} className="flex flex-col gap-2">
          <h2 className="text-lg font-semibold">
            {t("printReview.pages")}{" "}
            <span className="text-sm font-normal text-fg-muted">
              {t("printReview.pageCount", { count: data.total })}
            </span>
          </h2>
          <ul className="grid grid-cols-1 gap-3">
            {data.pages.map((item) => (
              <PageSuggestion
                key={item.id}
                item={item}
                books={books.data}
                busy={busy}
                onAccept={actions.acceptPage}
                onReject={actions.rejectPage}
              />
            ))}
          </ul>
          <Pagination
            page={page}
            pageCount={pageCountOf(data.total, REVIEW_PAGE_SIZE)}
            onPageChange={setPage}
            label={t("printReview.listPages")}
          />
        </section>
      )}

      {rejecting && (
        <RejectDialog
          edition={rejecting.target === "edition"}
          busy={busy}
          onCancel={() => setRejecting(undefined)}
          onReject={(reason) => run({ ...rejecting, kind: "reject", reason })}
        />
      )}
      <Dialog
        open={confirmStale !== undefined}
        onClose={() => setConfirmStale(undefined)}
        dismissible={!busy}
        title={t("printReview.staleTitle")}
        footer={
          <>
            <Button onClick={() => setConfirmStale(undefined)} disabled={busy}>
              {t("printReview.cancel")}
            </Button>
            <Button
              variant="primary"
              disabled={busy}
              onClick={() =>
                confirmStale !== undefined &&
                run({ target: "page", id: confirmStale, kind: "accept", force: true })
              }
            >
              {t("printReview.acceptAnyway")}
            </Button>
          </>
        }
      >
        <p>{t("printReview.staleText")}</p>
      </Dialog>
    </>
  );
}
