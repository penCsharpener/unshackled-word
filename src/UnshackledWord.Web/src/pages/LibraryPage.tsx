import { useTranslation } from "react-i18next";
import { Link, Navigate, useSearchParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { Tabs } from "@/components/Tabs";
import { useAuth } from "@/lib/auth/AuthContext";
import { GoalsTab, NewGoalLink } from "./books/goals/GoalsTab";
import { LibraryTab } from "./books/LibraryTab";
import { MineTab } from "./books/MineTab";

/** The first one is the default and has no `?tab=`. */
const TABS = [
  { key: "mine", label: "bookReading.mine", Panel: MineTab },
  { key: "goals", label: "studyGoals.title", Panel: GoalsTab },
  { key: "library", label: "library.back", Panel: LibraryTab },
] as const;

/** `/books`: the own books and the shared library (roadmap 0047). */
export function LibraryPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const [params, setParams] = useSearchParams();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  const tab = TABS.find(({ key }) => key === params.get("tab")) ?? TABS[0];

  // search and page of the library stay in the URL
  function show(key: string) {
    setParams((previous) => {
      const next = new URLSearchParams(previous);
      if (key === TABS[0].key) next.delete("tab");
      else next.set("tab", key);
      return next;
    });
  }

  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">{t("library.heading")}</h1>
          <p className="text-fg-muted">{t("bookReading.private")}</p>
        </div>
        {tab.key === "goals" ? (
          <NewGoalLink />
        ) : (
          <Link to="/books/new" className={`${buttonClasses()} pointer-coarse:min-h-11`}>
            {t("library.add")}
          </Link>
        )}
      </div>
      <Tabs
        idPrefix="books"
        touch
        label={t("library.heading")}
        tabs={TABS.map(({ key, label }) => ({ key, label: t(label) }))}
        active={tab.key}
        onChange={show}
      >
        <tab.Panel />
      </Tabs>
    </section>
  );
}
