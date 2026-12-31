import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { useBibleStructure } from "@/lib/bible/queries";
import { type MyNotesQuery, noteFirstLine, noteHref } from "@/lib/notes/api";
import { noteReference } from "@/lib/notes/display";
import { useMyNotes } from "@/lib/notes/queries";

const NEWEST: MyNotesQuery = { skip: 0, take: 3 };

/** Card "Meine Notizen" (roadmap 0046.4f): total and the three newest; nothing for someone without notes. */
export function NotesCard() {
  const { t, i18n } = useTranslation();
  const { data, status, refetch } = useMyNotes(NEWEST, { staleTime: 0 });
  const structure = useBibleStructure();
  if (status === "success" && data.total === 0) return null;

  const total = data?.total ?? 0;
  return (
    <DashboardCard
      heading={t("dashboard.cards.notes.heading")}
      // the references need the book names; without them (error) the book number stands in, as on /notes
      status={status === "success" && structure.isPending ? "pending" : status}
      onRetry={() => void refetch()}
      main={t("notes.mine.count", {
        count: total,
        formatted: total.toLocaleString(i18n.language),
      })}
      action={
        <Link to="/notes" className={buttonClasses()}>
          {t("dashboard.cards.notes.all")}
        </Link>
      }
    >
      <ul className="flex flex-col gap-2">
        {data?.notes.map((note) => (
          <li key={note.id} className="min-w-0">
            <Link to={noteHref(note)} className="font-medium text-accent hover:underline">
              {noteReference(note, structure.data, i18n.language)}
            </Link>
            <p className="truncate">{noteFirstLine(note.bodyLinked)}</p>
          </li>
        ))}
      </ul>
    </DashboardCard>
  );
}
