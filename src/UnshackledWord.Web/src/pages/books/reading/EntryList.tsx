import { memo, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { readingsApi } from "@/lib/readings/api";
import { formatDay, rangeLabel } from "@/lib/readings/format";
import { localToday } from "@/lib/readings/rules";
import type { Reading, ReadingEntry } from "@/lib/readings/types";
import { EntryRow } from "./EntryRow";
import { useEntrySave } from "./useEntrySave";

const NONE: ReadingEntry[] = [];

/** Neighbours of the same day, in the order of the server (newest first, "vorher gelesen" last). */
function byDay(entries: ReadingEntry[]) {
  const days: { day: string; newPages: number; entries: ReadingEntry[] }[] = [];
  for (const entry of entries) {
    const day = entry.readOn ?? "";
    const last = days[days.length - 1];
    if (last?.day === day) {
      last.entries.push(entry);
      last.newPages += entry.newPages;
    } else days.push({ day, newPages: entry.newPages, entries: [entry] });
  }
  return days;
}

const sameEntry = (a: ReadingEntry, b: ReadingEntry) =>
  a.readOn === b.readOn && a.fromPage === b.fromPage && a.toPage === b.toPage;

export interface EntryListProps {
  reading: Reading;
}

/** "Einträge", grouped by day. A deleted entry can be brought back until the next deletion. */
export const EntryList = memo(function EntryList({ reading }: EntryListProps) {
  const { t, i18n } = useTranslation();
  const editable = reading.state === "open";
  const entries = reading.entries ?? NONE;
  const [editing, setEditing] = useState<number | null>(null);
  const [deleted, setDeleted] = useState<ReadingEntry | null>(null);
  const [failure, setFailure] = useState("");
  /** The entry whose "Ändern" gets the focus once it is there, as `saved` if it was changed. */
  const [focusEntry, setFocusEntry] = useState<{ id: number; saved?: ReadingEntry } | null>(null);
  const section = useRef<HTMLElement>(null);
  const undo = useRef<HTMLButtonElement>(null);
  const days = useMemo(() => byDay(entries), [entries]);

  const removal = useEntrySave<ReadingEntry>(
    (entry) => readingsApi.deleteEntry(reading.id, entry.id),
    (_, entry) => {
      setDeleted(entry);
      setFailure("");
    },
    (_, message) => setFailure(message),
  );
  const restore = useEntrySave<ReadingEntry>(
    (entry) =>
      readingsApi.addEntry(reading.id, {
        fromPage: entry.fromPage,
        toPage: entry.toPage,
        ...(entry.readOn ? { readOn: entry.readOn } : { before: true }),
      }),
    (restored) => {
      setDeleted(null);
      setFailure("");
      const known = new Set(entries.map((entry) => entry.id));
      const added = restored.entries?.find((entry) => !known.has(entry.id));
      setFocusEntry(added ? { id: added.id } : null);
    },
    (_, message) => setFailure(message),
  );

  useEffect(() => {
    if (deleted) undo.current?.focus();
  }, [deleted]);
  useEffect(() => {
    if (!focusEntry) return;
    const { id, saved } = focusEntry;
    // a changed entry may move to another day: wait for the new list, else the focus is lost with the old row
    if (saved && !entries.some((entry) => entry.id === id && sameEntry(entry, saved))) return;
    const button = section.current?.querySelector<HTMLElement>(`[data-edit="${id}"]`);
    if (!button) return;
    button.focus();
    setFocusEntry(null);
  });

  // the rows are memoized: the handlers must stay the same
  const remove = useRef(removal.save);
  remove.current = removal.save;
  const onDelete = useCallback((entry: ReadingEntry) => remove.current(entry), []);
  const onClose = useCallback((id: number, saved?: ReadingEntry) => {
    setEditing(null);
    setFocusEntry({ id, saved });
  }, []);

  const today = localToday();
  const heading = (day: string) => {
    if (!day) return t("bookReading.before");
    const text = formatDay(day, i18n.language, {
      weekday: "long",
      day: "numeric",
      month: "long",
      ...(day.slice(0, 4) === today.slice(0, 4) ? {} : { year: "numeric" as const }),
    });
    return day === today ? t("bookReading.today", { date: text }) : text;
  };

  return (
    <section
      ref={section}
      className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-4"
    >
      <h2 className="text-lg font-semibold">{t("bookReading.entries")}</h2>
      {editable && deleted && (
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-md bg-surface-muted p-3">
          <p role="status">{t("bookReading.deleted", { pages: rangeLabel(t, deleted) })}</p>
          <Button
            ref={undo}
            className="pointer-coarse:min-h-11"
            disabled={restore.busy}
            onClick={() => restore.save(deleted)}
          >
            {t("bookReading.undo")}
          </Button>
        </div>
      )}
      <FormError message={failure} />
      {days.length === 0 && <p className="text-sm text-fg-muted">{t("bookReading.noEntries")}</p>}
      {days.map(({ day, newPages, entries: ofDay }) => (
        <div key={day || "before"} className="flex flex-col gap-1">
          <div className="flex flex-wrap justify-between gap-x-4">
            <h3 className="font-semibold">{heading(day)}</h3>
            <p className="text-sm text-fg-muted">
              {!day
                ? t("bookReading.undated")
                : newPages > 0
                  ? t("bookReading.newPages", { count: newPages })
                  : t("bookReading.noNewPages")}
            </p>
          </div>
          <ul className="flex flex-col gap-1">
            {ofDay.map((entry) => (
              <EntryRow
                key={entry.id}
                entry={entry}
                reading={reading}
                editable={editable}
                editing={editing === entry.id}
                busy={removal.busy}
                onEdit={setEditing}
                onClose={onClose}
                onDelete={onDelete}
              />
            ))}
          </ul>
        </div>
      ))}
    </section>
  );
});
