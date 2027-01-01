import { useTranslation } from "react-i18next";
import { Navigate, useSearchParams } from "react-router";
import { Tabs } from "@/components/Tabs";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import type { EntryKind } from "@/lib/library/types";
import { LibrarySearch } from "./books/LibraryTab";
import { EntryResults } from "./editLibrary/EntryResults";

const TABS: EntryKind[] = ["authors", "publishers", "books"];

/** `/edit/library` (roadmap 0047.9): maintainers correct and merge the shared entries; `?tab=`, `?q=`, `?page=`. */
export function EditLibraryPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [params, setParams] = useSearchParams();
  const tab = TABS.find((key) => key === params.get("tab")) ?? "authors";
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  if (!hasWriteRole(user)) {
    return (
      <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 p-4">
        <h1 className="text-2xl font-semibold">{t("library.manage.heading")}</h1>
        <p role="alert" className="text-error">
          {t("admin.forbidden")}
        </p>
      </section>
    );
  }
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <h1 className="text-2xl font-semibold">{t("library.manage.heading")}</h1>
      <Tabs
        label={t("library.manage.heading")}
        tabs={TABS.map((key) => ({ key, label: t(`library.manage.tabs.${key}`) }))}
        active={tab}
        onChange={(key) => setParams({ tab: key })}
      >
        {/* keyed: a search still resting must not land in the next tab */}
        <LibrarySearch
          key={tab}
          label={t(`library.manage.search.${tab}`)}
          placeholder={
            tab === "books" ? t("library.searchPlaceholder") : t("library.manage.namePlaceholder")
          }
        />
        <EntryResults key={`results-${tab}`} kind={tab} />
      </Tabs>
    </section>
  );
}
