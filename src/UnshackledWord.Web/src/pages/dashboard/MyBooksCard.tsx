import { useQuery } from "@tanstack/react-query";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { useAuth } from "@/lib/auth/AuthContext";
import { readingKeys, readingsApi } from "@/lib/readings/api";
import { dueText } from "@/lib/readings/format";
import type { Reading } from "@/lib/readings/types";

const SHOWN = 3;
const latest = (readings: Reading[]) => readings.slice(0, SHOWN);

/** Card "Meine Bücher" (roadmap 0047.8f): the open books read last; nothing without one. */
export const MyBooksCard = memo(function MyBooksCard() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const { data, status, errorUpdateCount, refetch } = useQuery({
    queryKey: readingKeys.open(user?.userId),
    queryFn: ({ signal }) => readingsApi.list(signal, "open"),
    select: latest,
    staleTime: 0,
  });
  // No frame on the first load, which would flash for someone without books; a retry keeps it.
  if (data?.length === 0 || (status === "pending" && errorUpdateCount === 0)) return null;

  return (
    <DashboardCard
      heading={t("bookReading.mine")}
      status={status}
      onRetry={() => void refetch()}
      action={
        <Link to="/books" className={buttonClasses()}>
          {t("dashboard.cards.books.all")}
        </Link>
      }
    >
      <ul className="flex flex-col gap-3">
        {data?.map((reading) => (
          <BookLine key={reading.id} reading={reading} />
        ))}
      </ul>
    </DashboardCard>
  );
});

const BookLine = memo(function BookLine({ reading: { book, numbers } }: { reading: Reading }) {
  const { t } = useTranslation();
  const due = dueText(t, numbers);
  return (
    <li className="min-w-0">
      <Link
        to={`/books/${book.id}`}
        className="flex flex-col gap-1 rounded-md hover:bg-surface-muted"
      >
        <span className="text-base font-semibold wrap-break-word text-fg">{book.title}</span>
        <ReadingProgressBar
          read={numbers.pagesRead}
          total={numbers.pagesTotal}
          label={t("bookReading.ofPages", { read: numbers.pagesRead, count: numbers.pagesTotal })}
        />
        {due && <span>{due}</span>}
      </Link>
    </li>
  );
});
