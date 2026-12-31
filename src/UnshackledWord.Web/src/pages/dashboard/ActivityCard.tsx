import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { DashboardCard } from "@/components/DashboardCard";
import { DayBars } from "@/components/DayBars";
import { type Activity, calendarDate, useActivity } from "@/lib/dashboard/activity";

const daysOf = (activity: Activity) => activity.days;

/** Card "Letzte 4 Wochen" (roadmap 0046.5f): totals, bars per day and the same as a table; nothing without activity in these weeks. */
export function ActivityCard() {
  const { t, i18n } = useTranslation();
  const { data: days, status, refetch } = useActivity(daysOf);

  const view = useMemo(() => {
    const day = new Intl.DateTimeFormat(i18n.language, { day: "numeric", month: "short" });
    const counted = (count: number) => ({ count, formatted: count.toLocaleString(i18n.language) });
    const rows = (days ?? []).map(({ date, verses, reviews }) => {
      const name = day.format(calendarDate(date));
      return {
        date,
        name,
        verses: counted(verses),
        reviews: counted(reviews),
        verseTip: t("dashboard.cards.activity.verseTip", { day: name, ...counted(verses) }),
        reviewTip: t("dashboard.cards.activity.reviewTip", { day: name, ...counted(reviews) }),
      };
    });
    return {
      rows,
      verses: rows.map((row) => ({ key: row.date, value: row.verses.count, tip: row.verseTip })),
      reviews: rows.map((row) => ({ key: row.date, value: row.reviews.count, tip: row.reviewTip })),
      active: rows.filter((row) => row.verses.count + row.reviews.count > 0).length,
      totalVerses: counted(rows.reduce((sum, row) => sum + row.verses.count, 0)),
      totalReviews: counted(rows.reduce((sum, row) => sum + row.reviews.count, 0)),
    };
  }, [days, i18n.language, t]);

  if (status === "success" && view.active === 0) return null;
  return (
    <DashboardCard
      heading={t("dashboard.cards.activity.heading")}
      status={status}
      onRetry={() => void refetch()}
      main={t("dashboard.cards.activity.active", { active: view.active, days: view.rows.length })}
    >
      <p className="flex flex-wrap gap-x-6">
        <span>{t("dashboard.cards.activity.verses", view.totalVerses)}</span>
        <span>{t("dashboard.cards.activity.reviews", view.totalReviews)}</span>
      </p>
      <div className="mt-2 flex flex-col gap-4">
        <DayBars
          label={t("dashboard.cards.activity.versesPerDay")}
          days={view.verses}
          tone="read"
        />
        <DayBars
          label={t("dashboard.cards.activity.reviewsPerDay")}
          days={view.reviews}
          tone="accent"
        />
      </div>
      <p aria-hidden="true" className="flex justify-between text-xs">
        <span>{view.rows[0]?.name}</span>
        <span>{view.rows.at(-1)?.name}</span>
      </p>
      <details className="mt-2">
        <summary className="cursor-pointer">{t("dashboard.cards.activity.asTable")}</summary>
        <table className="mt-2 text-left tabular-nums">
          <thead>
            <tr>
              <th scope="col" className="pr-6">
                {t("dashboard.cards.activity.day")}
              </th>
              <th scope="col" className="pr-6 text-right">
                {t("dashboard.cards.activity.versesColumn")}
              </th>
              <th scope="col" className="text-right">
                {t("dashboard.cards.activity.reviewsColumn")}
              </th>
            </tr>
          </thead>
          <tbody>
            {view.rows.map((row) => (
              <tr key={row.date}>
                <th scope="row" className="pr-6 font-normal">
                  {row.name}
                </th>
                <td className="pr-6 text-right">{row.verses.formatted}</td>
                <td className="text-right">{row.reviews.formatted}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </DashboardCard>
  );
}
