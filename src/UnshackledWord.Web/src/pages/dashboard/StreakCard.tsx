import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { type Activity, useActivity } from "@/lib/dashboard/activity";

const streakOf = ({ days, currentStreak, longestStreak }: Activity) => ({
  verses: days.at(-1)?.verses ?? 0,
  reviews: days.at(-1)?.reviews ?? 0,
  currentStreak,
  longestStreak,
});

/** Card "Serie" (roadmap 0046.5f): days in a row and today's numbers; nothing for someone who was never active. */
export function StreakCard() {
  const { t, i18n } = useTranslation();
  const { data, status, refetch } = useActivity(streakOf);
  if (status === "success" && data.longestStreak === 0) return null;

  const { verses = 0, reviews = 0, currentStreak = 0, longestStreak = 0 } = data ?? {};
  const counted = (count: number) => ({ count, formatted: count.toLocaleString(i18n.language) });
  const today =
    verses + reviews > 0
      ? t("dashboard.cards.streak.today", {
          verses: t("dashboard.cards.activity.verses", counted(verses)),
          reviews: t("dashboard.cards.activity.reviews", counted(reviews)),
        })
      : t("dashboard.cards.streak.todayNothing");

  return (
    <DashboardCard
      heading={t("dashboard.cards.streak.heading")}
      status={status}
      onRetry={() => void refetch()}
      main={
        currentStreak > 0
          ? t("dashboard.cards.streak.current", counted(currentStreak))
          : t("dashboard.cards.streak.nothing")
      }
      action={
        <Link to="/reading" className={buttonClasses()}>
          {t("dashboard.cards.reading.progress")}
        </Link>
      }
    >
      <p>{t("dashboard.cards.streak.longest", counted(longestStreak))}</p>
      <p>{currentStreak > 0 ? today : t("dashboard.cards.streak.hint")}</p>
    </DashboardCard>
  );
}
