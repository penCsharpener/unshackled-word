import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { formatPercent } from "@/lib/format";
import { useMyCourses } from "@/lib/vocab/queries";

/** Card "Vokabeln" (roadmap 0046.4f): due cards of all courses, one line per started course, or how to start. */
export function VocabCard() {
  const { t, i18n } = useTranslation();
  const { data, status, refetch } = useMyCourses();
  const number = (value: number) => value.toLocaleString(i18n.language);

  // The API has no number of cards. Someone who learned the first words today has neither due nor known ones, so the text
  // without a course line must be true for them as well: it says that nothing is due, not that there are no cards.
  const started = (data?.courses ?? []).filter((course) => course.due || course.known);
  const due = started.reduce((sum, course) => sum + (course.due ?? 0), 0);

  return (
    <DashboardCard
      heading={t("dashboard.cards.vocab.heading")}
      status={status}
      onRetry={() => void refetch()}
      main={
        due > 0
          ? t("dashboard.cards.vocab.due", { count: due, formatted: number(due) })
          : t("dashboard.cards.vocab.nothingDue")
      }
      action={
        <Link to="/learn" className={buttonClasses()}>
          {t(started.length > 0 ? "dashboard.cards.vocab.learn" : "dashboard.cards.vocab.choose")}
        </Link>
      }
    >
      {started.length > 0 ? (
        started.map((course) => (
          <p key={course.code}>
            {t("dashboard.cards.vocab.course", {
              language: t(`learn.courses.languages.${course.track}`),
              due: number(course.due ?? 0),
              known: t("dashboard.cards.vocab.known", {
                count: course.known ?? 0,
                formatted: number(course.known ?? 0),
              }),
              coverage: formatPercent(course.coverage ?? 0, i18n.language),
            })}
          </p>
        ))
      ) : (
        <p>{t("dashboard.cards.vocab.startHint")}</p>
      )}
    </DashboardCard>
  );
}
