import { Fragment, memo, type ReactNode, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router";
import { BookChapterPicker } from "@/components/BookChapterPicker";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { NavCard } from "@/components/NavCard";
import { Tabs } from "@/components/Tabs";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole, isAdmin } from "@/lib/auth/roles";
import { useBibleStructure, useNoBibleText } from "@/lib/bible/queries";
import { type NavCounts, useOpenCounts } from "@/lib/maintainer/openCounts";
import {
  cardGroups,
  MAINTAINER_GROUPS,
  type NavGroupKey,
  OVERVIEW_GROUPS,
} from "@/lib/nav/navItems";
import { ActivityCard } from "./dashboard/ActivityCard";
import { ContinueReadingCard } from "./dashboard/ContinueReadingCard";
import { MyBooksCard } from "./dashboard/MyBooksCard";
import { NotesCard } from "./dashboard/NotesCard";
import { StreakCard } from "./dashboard/StreakCard";
import { StudyGoalCard } from "./dashboard/StudyGoalCard";
import { VocabCard } from "./dashboard/VocabCard";

/** A row of cards of equal width, however many there are; stacked below 64rem. It takes no space while all are absent. */
const CARD_ROW = "grid gap-4 empty:hidden lg:auto-cols-fr lg:grid-flow-col";
/** Two cards, the first one wider; one alone takes the whole row. */
const WIDE_FIRST_ROW =
  "grid gap-4 empty:hidden lg:grid-cols-5 lg:*:col-span-2 lg:*:first:col-span-3 lg:*:only:col-span-full";

/** The dummy's thirds (roadmap 0047.8f): the books take two, the goal one; either alone takes the row. */
const BOOKS_ROW =
  "grid gap-4 empty:hidden lg:grid-cols-3 lg:*:first:col-span-2 lg:*:only:col-span-full";

/** The dashboard: holds only the tab, every block below loads and re-renders on its own. */
export function BiblePage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const maintainerAsked = searchParams.get("tab") === "maintainer";

  function selectTab(key: string) {
    setSearchParams(
      (params) => {
        const next = new URLSearchParams(params);
        if (key === "maintainer") next.set("tab", key);
        else next.delete("tab");
        return next;
      },
      { replace: true },
    );
  }

  return (
    <>
      <title>{t("bible.title")}</title>
      <h1 className="font-scripture text-4xl font-semibold">{t("bible.title")}</h1>
      <p className="mt-2 mb-6 text-fg-muted">{t("bible.lead")}</p>
      <NoTextNotice />
      {hasWriteRole(user) ? (
        <Tabs
          label={t("dashboard.tabs.label")}
          idPrefix="dashboard"
          tabs={[
            { key: "overview", label: t("dashboard.tabs.overview") },
            { key: "maintainer", label: t("dashboard.tabs.maintainer") },
          ]}
          active={maintainerAsked ? "maintainer" : "overview"}
          onChange={selectTab}
        >
          {maintainerAsked ? <Maintenance /> : <Overview />}
        </Tabs>
      ) : (
        // Until the session is known, the address of the maintainer tab does not flash the overview.
        !(maintainerAsked && status === "loading") && (
          <div className="flex min-w-0 flex-col gap-6">
            <Overview />
          </div>
        )
      )}
    </>
  );
}

/** Blocks of the overview, stacked by the parent; the page's blocks are siblings here. */
const Overview = memo(function Overview() {
  return (
    <>
      <SignedIn>
        <div className={CARD_ROW}>
          <ContinueReadingCard />
          <VocabCard />
          <StreakCard />
        </div>
        <div className={BOOKS_ROW}>
          <MyBooksCard />
          <StudyGoalCard />
        </div>
      </SignedIn>
      <Picker />
      <SignedIn>
        <div className={WIDE_FIRST_ROW}>
          <ActivityCard />
          <NotesCard />
        </div>
      </SignedIn>
      <LinkGroups groups={OVERVIEW_GROUPS} />
    </>
  );
});

/** Tab "Pflege": the links are there at once, the counts follow; mounted only for maintainers, so nobody else asks for them. */
const Maintenance = memo(function Maintenance() {
  const { data, isError, refetch } = useOpenCounts();
  return (
    <LinkGroups
      groups={MAINTAINER_GROUPS}
      // after an error an old number would pass for a current one
      counts={isError ? undefined : data}
      onRetryCounts={isError ? refetch : undefined}
    />
  );
});

/** Personal cards: without a session they are not mounted, so they ask for nothing; another account starts afresh. */
function SignedIn({ children }: { children: ReactNode }) {
  const { status, user } = useAuth();
  return status === "authenticated" ? <Fragment key={user?.userId}>{children}</Fragment> : null;
}

function NoTextNotice() {
  const { t } = useTranslation();
  const noText = useNoBibleText();
  const { user } = useAuth();
  if (!noText) return null;
  return (
    <EmptyState className="mb-6">
      <p role="status">{t("bible.noText.message")}</p>
      {isAdmin(user) && (
        <Link to="/edit/setup" className="text-accent underline">
          {t("bible.noText.setupLink")}
        </Link>
      )}
    </EmptyState>
  );
}

function Picker() {
  const { t } = useTranslation();
  const structure = useBibleStructure();
  return structure.isError ? (
    <div role="alert" className="flex flex-wrap items-center gap-4">
      <p>{t("bible.structureError")}</p>
      <Button variant="secondary" onClick={() => structure.refetch()}>
        {t("bible.retry")}
      </Button>
    </div>
  ) : (
    <BookChapterPicker books={structure.data} mode="inline" />
  );
}

/** Headed groups of link cards the user may open; nothing until the session is known, so no group appears and vanishes. */
const LinkGroups = memo(function LinkGroups({
  groups,
  counts,
  onRetryCounts,
}: {
  groups: readonly NavGroupKey[];
  /** Open items by the key of the entry. */
  counts?: NavCounts;
  /** Set when the counts could not be loaded: the group "Prüfen" says so. */
  onRetryCounts?: () => unknown;
}) {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const visible = useMemo(
    () => (status === "loading" ? [] : cardGroups(groups, user)),
    [groups, status, user],
  );
  return visible.map((group) => (
    <section key={group.key} aria-labelledby={`dashboard-group-${group.key}`}>
      <h2 id={`dashboard-group-${group.key}`} className="text-lg font-semibold">
        {t(`dashboard.groups.${group.key}`)}
      </h2>
      {group.key === "review" && onRetryCounts && (
        <div className="flex flex-wrap items-center gap-2 text-sm text-fg-muted">
          <p role="status">{t("dashboard.countsError")}</p>
          <Button variant="ghost" size="sm" onClick={() => void onRetryCounts()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      <ul className="mt-2 grid grid-cols-2 gap-3 lg:grid-cols-3 xl:grid-cols-4 fhd:grid-cols-6">
        {group.items.map((item) => (
          <li key={item.key} className="min-w-0">
            <NavCard
              to={item.to}
              label={t(item.label)}
              description={t(`dashboard.items.${item.key}`)}
              count={counts?.[item.key]}
            />
          </li>
        ))}
      </ul>
    </section>
  ));
});
