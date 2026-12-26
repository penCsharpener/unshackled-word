import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { StatTile } from "@/components/StatTile";
import { StatusBadge } from "@/components/StatusBadge";
import { formatTokens } from "@/lib/agent/format";
import type { BibleStructureBook, Speaker } from "@/lib/bible/types";
import type {
  SpeakerCalibration,
  SpeakerCalibrationDifference,
  SpeakerRunReport as SpeakerRunReportData,
  SpeakerRunReportItem,
} from "@/lib/speakerAi/api";
import { formatShare, PASSING_SHARE, passageHref, passageLabel, speakerName } from "./shared";

/** Items the report endpoint answers at most. */
const MAX_ITEMS = 500;
const UNKNOWN_ALLOWED = 0.2;

type Books = readonly BibleStructureBook[] | undefined;

const ROW = "flex flex-wrap items-baseline gap-x-3 gap-y-1 rounded-md bg-surface-muted px-3 py-2";
const LIST = "grid max-h-80 gap-1 overflow-y-auto";

const OpenPassage = memo(function OpenPassage({
  item,
  books,
  suggested,
}: {
  item: SpeakerRunReportItem;
  books: Books;
  suggested?: string;
}) {
  const { t, i18n } = useTranslation();
  const name = suggested ?? item.name;
  return (
    <li className={ROW} data-testid="speaker-report-item">
      <Link
        to={passageHref(item.bibleBookId, item.chapter, item.verse, true)}
        className="font-medium text-accent underline"
      >
        {passageLabel(
          books,
          i18n.language,
          item.bibleBookId,
          item.chapter,
          item.verse,
          item.toVerse ?? item.verse,
        )}
      </Link>
      <span>{t(`speakerReview.ai.report.kinds.${item.kind}`)}</span>
      {name ? <span>{t("speakerReview.ai.report.suspected", { name })}</span> : null}
      {item.reason ? <span className="break-words text-fg-muted">{item.reason}</span> : null}
    </li>
  );
});

const Difference = memo(function Difference({
  difference,
  books,
  speakers,
}: {
  difference: SpeakerCalibrationDifference;
  books: Books;
  speakers: readonly Speaker[];
}) {
  const { t, i18n } = useTranslation();
  const narrator = t("bible.speakers.edit.narrator");
  const source =
    difference.expected === undefined
      ? narrator
      : speakerName(speakers, difference.expected, i18n.language);
  const answer =
    difference.answer === "narrator"
      ? narrator
      : difference.answered !== undefined
        ? speakerName(speakers, difference.answered, i18n.language)
        : t(`speakerReview.ai.report.answers.${difference.answer}`);
  return (
    <li className={ROW} data-testid="speaker-report-difference">
      <Link
        to={passageHref(difference.bibleBookId, difference.chapter, difference.verse, true)}
        className="font-medium text-accent underline"
      >
        {passageLabel(
          books,
          i18n.language,
          difference.bibleBookId,
          difference.chapter,
          difference.verse,
          difference.verse,
        )}
      </Link>
      <span>{t(`speakerReview.ai.calibration.${difference.kind}`)}</span>
      <span dir="auto" className="break-words">
        {difference.words}
      </span>
      <span>{t("speakerReview.ai.calibration.source", { speaker: source })}</span>
      <span>{t("speakerReview.ai.calibration.answer", { speaker: answer })}</span>
      {difference.reason ? (
        <span className="break-words text-fg-muted">{difference.reason}</span>
      ) : null}
    </li>
  );
});

function Calibration({
  calibration,
  books,
  speakers,
}: {
  calibration: SpeakerCalibration;
  books: Books;
  speakers: readonly Speaker[];
}) {
  const { t, i18n } = useTranslation();
  const number = (value: number) => formatTokens(value, i18n.language);
  const share = (value: number) => formatShare(value, i18n.language);
  const differences = calibration.differences ?? [];
  return (
    <div className="grid gap-2" data-testid="speaker-calibration">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium">
          {t("speakerReview.ai.calibration.result", { percent: share(calibration.agreement) })}
        </span>
        <StatusBadge tone={calibration.passed ? "ok" : "warning"}>
          {t(`speakerReview.ai.calibration.${calibration.passed ? "badgePassed" : "badgeFailed"}`)}
        </StatusBadge>
      </div>
      <p className="text-fg-muted">
        {t("speakerReview.ai.calibration.threshold", {
          needed: share(PASSING_SHARE),
          allowed: share(UNKNOWN_ALLOWED),
          unknown: share(calibration.unknownShare),
          verses: number(calibration.verses),
          words: number(calibration.words),
        })}
      </p>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
        {(["matching", "wrong", "border", "unknown"] as const).map((key) => (
          <StatTile
            key={key}
            title={
              <span className="whitespace-normal">{t(`speakerReview.ai.calibration.${key}`)}</span>
            }
            value={number(calibration[key])}
          />
        ))}
        <StatTile
          title={
            <span className="whitespace-normal">{t("speakerReview.ai.calibration.right")}</span>
          }
          value={t("speakerReview.ai.calibration.ofAll", {
            right: number(calibration.speechesRight),
            all: number(calibration.speeches),
          })}
        />
      </div>
      {differences.length > 0 ? (
        <>
          <h3 className="font-medium">{t("speakerReview.ai.calibration.differences")}</h3>
          <ul className={LIST}>
            {differences.map((d) => (
              <Difference
                key={`${d.bibleBookId}:${d.chapter}:${d.verse}:${d.from}:${d.kind}`}
                difference={d}
                books={books}
                speakers={speakers}
              />
            ))}
          </ul>
        </>
      ) : null}
      <p className="text-fg-muted">{t("speakerReview.ai.calibration.limits")}</p>
    </div>
  );
}

/** Report of a finished or stopped `speaker-tag` run (roadmap 0041.8f). */
export function SpeakerRunReport({
  report,
  books,
}: {
  report: SpeakerRunReportData;
  books: Books;
}) {
  const { t, i18n } = useTranslation();
  const number = (value: number) => formatTokens(value, i18n.language);
  const { calibration, review, speakers } = report;
  const counts = {
    proposed: number(report.proposed),
    unknown: number(report.unknown),
    invalid: number(report.invalid),
  };

  return (
    <details open data-testid="speaker-run-report">
      <summary className="cursor-pointer font-medium">
        {calibration
          ? t("speakerReview.ai.report.calibrationTitle")
          : t("speakerReview.ai.report.title", counts)}
      </summary>
      <div className="mt-2 grid gap-3">
        <p className="text-fg-muted">
          {t("speakerReview.ai.report.passages", {
            done: number(report.answered),
            total: number(report.passages),
            failed: number(report.failed),
          })}
        </p>
        {calibration ? (
          <Calibration calibration={calibration} books={books} speakers={speakers} />
        ) : (
          <>
            <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
              <StatTile title={t("speakerReview.ai.report.proposed")} value={counts.proposed} />
              <StatTile title={t("speakerReview.ai.report.unknown")} value={counts.unknown} />
              <StatTile title={t("speakerReview.ai.report.invalid")} value={counts.invalid} />
              <StatTile title={t("speakerReview.ai.report.same")} value={number(report.same)} />
            </div>
            <p className="text-fg-muted">
              {t("speakerReview.ai.report.review", {
                pending: number(review.pending),
                accepted: number(review.accepted),
                changed: number(review.changed),
                rejected: number(review.rejected),
                superseded: number(review.superseded),
              })}
              {report.overtaken > 0
                ? ` ${t("speakerReview.ai.report.overtaken", { count: report.overtaken })}`
                : ""}
            </p>
          </>
        )}
        {report.items.length > 0 ? (
          <>
            <h3 className="font-medium">{t("speakerReview.ai.report.items")}</h3>
            <ul className={LIST}>
              {report.items.map((item) => (
                <OpenPassage
                  key={`${item.kind}:${item.id ?? `${item.bibleBookId}:${item.chapter}:${item.verse}`}`}
                  item={item}
                  books={books}
                  suggested={
                    item.suggestedSpeakerId === undefined
                      ? undefined
                      : speakerName(speakers, item.suggestedSpeakerId, i18n.language)
                  }
                />
              ))}
            </ul>
            {report.items.length >= MAX_ITEMS ? (
              <p className="text-fg-muted">
                {t("speakerReview.ai.report.truncated", { max: MAX_ITEMS })}
              </p>
            ) : null}
          </>
        ) : null}
      </div>
    </details>
  );
}
