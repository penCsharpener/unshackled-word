import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { useColorGroups } from "@/lib/colorLayers/groups";

/** All word groups (`/color-groups`, roadmap 0045); maintainers create one. */
export function ColorGroupsPage() {
  const { t } = useTranslation();
  const maintainer = hasWriteRole(useAuth().user);
  const query = useColorGroups();
  const groups = query.data;

  return (
    <section className="mx-auto flex w-full max-w-5xl flex-col gap-4 md:p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">{t("colorGroups.title")}</h1>
        {maintainer && (
          <Link to="/color-groups/new" className={buttonClasses({ variant: "primary" })}>
            {t("colorGroups.new")}
          </Link>
        )}
      </div>
      <p className="text-fg-muted">{t("colorGroups.intro")}</p>
      <FormError
        message={query.isError ? describeApiError(query.error, t("colorGroups.loadFailed")) : ""}
      />
      {query.isPending && <p className="text-sm text-fg-muted">{t("colorGroups.loading")}</p>}
      {groups?.length === 0 && <EmptyState>{t("colorGroups.empty")}</EmptyState>}
      {!!groups?.length && (
        <ul className="grid gap-3" aria-label={t("colorGroups.title")}>
          {groups.map((group) => (
            <li key={group.id} className="min-w-0 rounded-lg border border-border bg-surface p-4">
              <h2 className="break-words text-lg font-semibold">
                <Link to={`/color-groups/${group.id}`} className="text-accent hover:underline">
                  {group.name}
                </Link>
              </h2>
              {group.description && <p className="break-words text-sm">{group.description}</p>}
              <p className="text-sm text-fg-muted">
                {t("colorGroups.words", { count: group.keyCount })},{" "}
                {t("colorGroups.usedBy", { count: group.ruleCount })}
              </p>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
