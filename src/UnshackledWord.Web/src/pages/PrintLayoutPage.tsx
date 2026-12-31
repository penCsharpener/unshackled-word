import { useTranslation } from "react-i18next";
import { Link, Navigate, useParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ApiError, describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { usePrintLayout } from "@/lib/printLayouts/queries";
import { LayoutDetails } from "./printLayouts/LayoutDetails";
import { LayoutStateBadge } from "./printLayouts/LayoutStateBadge";
import { RecordedProgress, StateNote } from "./printLayouts/LayoutStatus";
import { PageMap } from "./printLayouts/PageMap";
import { PrintLayoutForm } from "./printLayouts/PrintLayoutForm";
import { printPagePath } from "./printLayouts/PrintPageEditor";

function BackLink() {
  const { t } = useTranslation();
  return (
    <Link to="/print-layouts" className="self-start text-sm text-accent hover:underline">
      ‹ {t("printLayouts.back")}
    </Link>
  );
}

const SECTION = "mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4";

/** `/print-layouts/new`: a maintainer's edition is active at once, anybody else's is a proposal. */
export function NewPrintLayoutPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return (
    <section className={SECTION}>
      <BackLink />
      <h1 className="text-2xl font-semibold">{t("printLayouts.newTitle")}</h1>
      <PrintLayoutForm />
    </section>
  );
}

/** `/print-layouts/:id`: the details; the form for maintainers, and for the author while it is proposed. */
export function PrintLayoutPage() {
  const { t } = useTranslation();
  const { id: param } = useParams();
  const id = param && /^\d{1,9}$/.test(param) ? Number(param) : undefined;
  const { user } = useAuth();
  const query = usePrintLayout(id);
  const layout = query.data;
  const missing =
    id === undefined || (query.error instanceof ApiError && query.error.status === 404);
  const canChange =
    !!layout && !!user && (hasWriteRole(user) || (layout.state === "proposed" && !!layout.own));

  return (
    <section className={SECTION}>
      <BackLink />
      {missing ? (
        <EmptyState>{t("printLayouts.errors.notFound")}</EmptyState>
      ) : (
        <>
          <FormError
            message={
              query.isError ? describeApiError(query.error, t("printLayouts.loadFailed")) : ""
            }
          />
          {query.isPending && <p className="text-sm text-fg-muted">{t("printLayouts.loading")}</p>}
        </>
      )}
      {layout && !missing && (
        <>
          <div className="flex flex-col items-start gap-2">
            <h1 className="max-w-full break-words text-2xl font-semibold">{layout.name}</h1>
            <LayoutStateBadge state={layout.state} />
            <StateNote layout={layout} />
          </div>
          <RecordedProgress layout={layout} />
          {user && layout.state !== "rejected" && (
            <Link
              to={printPagePath(layout.id, layout.firstPage)}
              className={`self-start ${buttonClasses({ variant: "primary" })}`}
            >
              {t("printPage.title")}
            </Link>
          )}
          <PageMap
            key={layout.id}
            layout={layout}
            canOpen={!!user && layout.state !== "rejected"}
          />
          {canChange ? (
            <PrintLayoutForm key={layout.id} layout={layout} />
          ) : (
            <LayoutDetails layout={layout} />
          )}
        </>
      )}
    </section>
  );
}
