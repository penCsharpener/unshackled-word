import type { TFunction } from "i18next";
import { memo, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ProgressBar } from "@/components/ProgressBar";
import { Switch } from "@/components/Switch";
import { daysBetween, formatDay } from "@/lib/readings/format";
import { localToday } from "@/lib/readings/rules";
import { setCountSkippedDays, useCountSkippedDays } from "@/lib/readings/skippedDays";
import type { ReadingNumbers, ReadingSpeed } from "@/lib/readings/types";

const MUTED = "text-sm text-fg-muted";
const BIG = "text-2xl font-semibold";

const relative = (t: TFunction, days: number) =>
  days === 0
    ? t("bookNumbers.relative.today")
    : days === 1
      ? t("bookNumbers.relative.tomorrow")
      : t("bookNumbers.relative.days", { count: days });

/**
 * Speed, forecast and due date of an open book or study goal (roadmap 0047.6f), with the switch "Ausgelassene Tage
 * mitzählen". `dueDate` is shown where the server answers no due (a goal with no open book); `dueAction` stands below
 * the due date and `dueForm` below the three columns.
 */
export const NumbersBlock = memo(function NumbersBlock({
  numbers,
  dueDate,
  dueAction,
  dueForm,
}: {
  numbers: ReadingNumbers;
  dueDate?: string;
  dueAction?: ReactNode;
  dueForm?: ReactNode;
}) {
  const { t } = useTranslation();
  const skipped = useCountSkippedDays();
  const chosen = skipped ? numbers.perCalendarDay : numbers.perReadingDay;
  const other = skipped ? numbers.perReadingDay : numbers.perCalendarDay;
  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        {(chosen || numbers.pagesRemaining > 0) && (
          <Column title={t("bookNumbers.speed")}>
            {chosen ? (
              <>
                <span className={BIG}>{t("bookNumbers.pages", { count: chosen.pages })}</span>
                <span>{t(`bookNumbers.per.${skipped ? "calendar" : "reading"}`)}</span>
                {other && (
                  <span className={MUTED}>
                    {t("bookNumbers.pages", { count: other.pages })}{" "}
                    {t(`bookNumbers.per.${skipped ? "reading" : "calendar"}`)}
                  </span>
                )}
              </>
            ) : (
              <>
                <span>{t("bookNumbers.noSpeed")}</span>
                <span className={MUTED}>{t("bookNumbers.noRecent")}</span>
              </>
            )}
          </Column>
        )}
        <Column title={t("bookNumbers.forecast")}>
          <Forecast numbers={numbers} skipped={skipped} chosen={chosen} other={other} />
        </Column>
        <Column title={t("bookNumbers.due")}>
          <Due numbers={numbers} dueDate={dueDate} />
          {dueAction}
        </Column>
      </div>
      {dueForm}
      <Switch className="self-start" checked={skipped} onCheckedChange={setCountSkippedDays}>
        {t("bookNumbers.skippedDays")}
      </Switch>
    </div>
  );
});

function Column({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex min-w-0 flex-col items-start gap-1">
      <h3 className={MUTED}>{title}</h3>
      {children}
    </div>
  );
}

function Forecast({
  numbers,
  skipped,
  chosen,
  other,
}: {
  numbers: ReadingNumbers;
  skipped: boolean;
  chosen?: ReadingSpeed;
  other?: ReadingSpeed;
}) {
  const { t, i18n } = useTranslation();
  const { pagesRemaining, noForecast, readingDays, due } = numbers;
  if (pagesRemaining === 0) return <span>{t("bookNumbers.allRead")}</span>;
  if (noForecast === "tooFewReadingDays" || noForecast === "noRecentReading") {
    return (
      <>
        <span>{t("bookNumbers.noForecast")}</span>
        <span className={MUTED}>
          {noForecast === "noRecentReading"
            ? t("bookNumbers.noRecentReading")
            : t("bookNumbers.tooFew", { count: readingDays })}
        </span>
      </>
    );
  }
  const today = localToday();
  const mine = skipped ? "goOn" : "everyDay";
  const theirs = skipped ? "everyDay" : "goOn";
  const gap =
    chosen?.finishOn && due && due.overdueDays === 0 ? daysBetween(chosen.finishOn, due.on) : null;
  return (
    <>
      {chosen?.finishOn ? (
        <>
          <span className={BIG}>{relative(t, daysBetween(today, chosen.finishOn))}</span>
          <span>
            {t("bookNumbers.finishedBy", {
              date: formatDay(chosen.finishOn, i18n.language),
            })}
            {gap === null
              ? ""
              : gap === 0
                ? `, ${t("bookNumbers.onDue")}`
                : `, ${t(gap > 0 ? "bookNumbers.beforeDue" : "bookNumbers.afterDue", { count: Math.abs(gap) })}`}
          </span>
          <span className={MUTED}>{t(`bookNumbers.basis.${mine}`, { count: readingDays })}</span>
        </>
      ) : (
        noForecast === "tooFarAhead" && (
          <>
            <span>{t("bookNumbers.noDate")}</span>
            <span className={MUTED}>
              {t(`bookNumbers.basis.${mine}`, { count: readingDays })} {t("bookNumbers.tooFar")}
            </span>
          </>
        )
      )}
      {other?.finishOn ? (
        <span className={MUTED}>
          {t(`bookNumbers.other.${theirs}`, {
            relative: relative(t, daysBetween(today, other.finishOn)),
            date: formatDay(other.finishOn, i18n.language, { day: "numeric", month: "long" }),
          })}
        </span>
      ) : (
        other &&
        noForecast === "tooFarAhead" && (
          <span className={MUTED}>{t(`bookNumbers.otherTooFar.${theirs}`)}</span>
        )
      )}
    </>
  );
}

function Due({ numbers, dueDate }: { numbers: ReadingNumbers; dueDate?: string }) {
  const { t, i18n } = useTranslation();
  const { due, pagesRemaining } = numbers;
  const on = due?.on ?? dueDate;
  if (!on) {
    return (
      <>
        <span>{t("bookNumbers.noDue")}</span>
        <span className={MUTED}>{t("bookNumbers.noDueHelp")}</span>
      </>
    );
  }
  const date = formatDay(on, i18n.language);
  if (due && due.overdueDays > 0 && pagesRemaining > 0) {
    return (
      <>
        <span className={BIG}>{t("bookNumbers.overdue", { count: due.overdueDays })}</span>
        <span>{t("bookNumbers.overdueText", { date, count: pagesRemaining })}</span>
      </>
    );
  }
  if (due?.pagesPerDay === undefined || pagesRemaining === 0) return <span>{date}</span>;
  const reached = due.today >= due.pagesPerDay;
  return (
    <>
      <span className={BIG}>{t("bookNumbers.perDay", { count: due.pagesPerDay })}</span>
      <span>
        {t("bookNumbers.until", {
          date,
          relative: relative(t, daysBetween(localToday(), on)),
        })}
      </span>
      <div className="self-stretch">
        <ProgressBar
          tone={reached ? "ok" : "info"}
          value={due.today}
          max={due.pagesPerDay}
          label={t("bookNumbers.todayLabel")}
          valueText={t("bookNumbers.ofPages", { today: due.today, count: due.pagesPerDay })}
        />
      </div>
      {reached && <span>{t("bookNumbers.reached")}</span>}
    </>
  );
}
