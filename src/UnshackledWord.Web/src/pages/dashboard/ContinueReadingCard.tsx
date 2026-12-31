import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { FormError } from "@/components/FormError";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { bookName, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { type Activity, calendarDate, useActivity } from "@/lib/dashboard/activity";
import { formatPercent } from "@/lib/format";
import { usePasses, usePassOverview } from "@/lib/reading/queries";
import { useContinueReading } from "@/lib/reading/useContinueReading";

const JOHN_1 = { bookId: 43, chapter: 1 };

const finishMonthOf = (activity: Activity) => activity.pace?.finishMonth;

/** Card "Weiterlesen" (roadmap 0046.4f): next chapter and progress of the active read-through, or how to start one. */
export function ContinueReadingCard() {
  const { t, i18n } = useTranslation();
  const passes = usePasses();
  const active = passes.data?.find((pass) => pass.isActive);
  const overviewQuery = usePassOverview(active?.id);
  const structure = useBibleStructure();
  // extra: the card does not wait for it and does not care when it fails
  const { data: finishMonth } = useActivity(finishMonthOf);
  const { target, opening, failed, continueReading } = useContinueReading(
    active?.id,
    overviewQuery,
  );

  const number = (value: number) => value.toLocaleString(i18n.language);
  const overview = overviewQuery.data;
  const isError = passes.isError || (active !== undefined && overviewQuery.isError);
  const isPending =
    passes.isPending || (active !== undefined && (!overview || structure.isPending));
  const frame = {
    status: isError ? "error" : isPending ? "pending" : "success",
    onRetry: () => {
      if (passes.isError) void passes.refetch();
      if (overviewQuery.isError) void overviewQuery.refetch();
    },
  } as const;

  const toReading = (label: string) => (
    <Link to="/reading" className={buttonClasses()}>
      {label}
    </Link>
  );

  if (frame.status !== "success") {
    return <DashboardCard {...frame} heading={t("dashboard.cards.reading.heading")} main="" />;
  }

  if (!active) {
    const finished = passes.data?.filter((pass) => pass.finishedAt !== undefined).length ?? 0;
    return passes.data?.length ? (
      <DashboardCard
        {...frame}
        heading={t("dashboard.cards.reading.progress")}
        main={t("dashboard.cards.reading.noActive")}
        action={toReading(t("dashboard.cards.reading.choose"))}
      >
        {finished > 0 && (
          <p>
            {t("dashboard.cards.reading.finishedPasses", {
              count: finished,
              formatted: number(finished),
            })}
          </p>
        )}
        <p>{t("dashboard.cards.reading.noActiveHint")}</p>
      </DashboardCard>
    ) : (
      <DashboardCard
        {...frame}
        heading={t("dashboard.cards.reading.progress")}
        main={t("dashboard.cards.reading.empty")}
        action={
          <Link to={chapterPath(JOHN_1)} className={buttonClasses({ variant: "primary" })}>
            {t("dashboard.cards.reading.startJohn")}
          </Link>
        }
      >
        <p>{t("dashboard.cards.reading.emptyHint")}</p>
      </DashboardCard>
    );
  }

  const { read = 0, total = 0, books = [] } = overview ?? {};
  const heading = t("dashboard.cards.reading.headingPass", { name: active.name });

  const targetBook = structure.data?.find((book) => book.id === target?.bookId);
  // undefined without the book names (their request failed)
  const reference =
    target && targetBook && `${bookName(targetBook, i18n.language)} ${target.chapter}`;
  const resume = target && (
    <Button variant="primary" disabled={opening} onClick={() => void continueReading()}>
      {read === 0 && reference
        ? t("dashboard.cards.reading.start", { reference })
        : t("dashboard.cards.reading.resume")}
    </Button>
  );

  if (read === 0) {
    return (
      <DashboardCard
        {...frame}
        heading={heading}
        main={t("dashboard.cards.reading.empty")}
        action={resume ?? toReading(t("dashboard.cards.reading.progress"))}
      >
        <p>{t("dashboard.cards.reading.tickHint")}</p>
        <FormError message={failed ? t("reading.overview.resumeFailed") : ""} />
      </DashboardCard>
    );
  }

  const finishedBooks = books.filter((book) => book.total > 0 && book.read >= book.total).length;
  return (
    <DashboardCard
      {...frame}
      heading={heading}
      main={
        target ? (
          <span className="font-scripture">
            {reference ?? t("dashboard.cards.reading.nextChapter")}
          </span>
        ) : (
          t("dashboard.cards.reading.done")
        )
      }
      action={resume ?? toReading(t("dashboard.cards.reading.finish"))}
    >
      <ReadingProgressBar
        read={read}
        total={total}
        label={t("dashboard.cards.reading.verses", {
          read: number(read),
          total: number(total),
          percent: formatPercent(total > 0 ? (read / total) * 100 : 0, i18n.language),
        })}
      />
      {finishedBooks > 0 && (
        <p>
          {t("dashboard.cards.reading.finishedBooks", {
            count: finishedBooks,
            formatted: number(finishedBooks),
          })}
        </p>
      )}
      {target && finishMonth && (
        <p>
          {t("dashboard.cards.reading.finishMonth", {
            month: new Intl.DateTimeFormat(i18n.language, {
              month: "long",
              year: "numeric",
            }).format(calendarDate(finishMonth)),
          })}
        </p>
      )}
      <FormError message={failed ? t("reading.overview.resumeFailed") : ""} />
    </DashboardCard>
  );
}
