import { type FormEvent, memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { readingsApi } from "@/lib/readings/api";
import { rangeLabel } from "@/lib/readings/format";
import { localToday } from "@/lib/readings/rules";
import type { EntryInput, Reading, ReadingEntry } from "@/lib/readings/types";
import { useCoarsePointer } from "@/lib/useCoarsePointer";
import {
  PageRangeFields,
  type RangeDraft,
  type RangeErrors,
  useCheckRange,
} from "./PageRangeFields";
import { useEntrySave } from "./useEntrySave";
import type { FocusRequest } from "./useReadingActions";

/**
 * Null is a field nobody has touched: `from` is the server's next page, which follows every change of the entries, `day`
 * is today, also when the page stays open past midnight.
 */
type Draft = Omit<RangeDraft, "from" | "day"> & { from: string | null; day: string | null };

const EMPTY: Draft = { from: null, to: "", day: null, before: false };

/** The errors of the server at the fields they belong to. */
export function serverRangeErrors(
  code: string | undefined,
  pages: string,
  day: string,
): RangeErrors | null {
  if (code === "pages") return { from: pages, to: pages };
  if (code === "readOn") return { day };
  return null;
}

export interface EntryFormProps {
  /** The part of the reading the form needs; the same object until the reading changes. */
  reading: Reading;
  focus: FocusRequest;
}

/** "Seiten eintragen". It holds what is typed, so typing renders nothing else. */
export const EntryForm = memo(function EntryForm({ reading, focus }: EntryFormProps) {
  const { t } = useTranslation();
  const toast = useToast();
  const check = useCheckRange(reading);
  const form = useRef<HTMLFormElement>(null);
  const to = useRef<HTMLInputElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const touch = useCoarsePointer();
  /** Saved on a touch screen: the focus leaves the field, which closes the on-screen keyboard. */
  const leave = useRef(false);
  const [draft, setDraft] = useState(EMPTY);
  const [errors, setErrors] = useState<RangeErrors>({});
  const [failure, setFailure] = useState("");
  /** Counts the refusals: each one moves the focus to the first of the fields. */
  const [refused, setRefused] = useState(0);
  const filled = (): RangeDraft => ({
    ...draft,
    from: draft.from ?? String(reading.nextPage ?? ""),
    day: draft.day ?? localToday(),
  });

  // when an action of the page, or the link on "Meine Bücher", asks for the form
  useEffect(() => {
    if (focus.current !== "to") return;
    focus.current = null;
    // the whole form in view, so that the on-screen keyboard does not cover its button
    if (touch) form.current?.scrollIntoView?.({ block: "start" });
    to.current?.focus({ preventScroll: touch });
  });
  useEffect(() => {
    if (refused > 0) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [refused]);

  const { busy, save } = useEntrySave<EntryInput>(
    (entry) => readingsApi.addEntry(reading.id, entry),
    (_, entry) => {
      setDraft(EMPTY);
      if (touch) leave.current = true;
      else to.current?.focus();
      toast.show(
        t("bookReading.added", { pages: rangeLabel(t, entry as ReadingEntry) }),
        "success",
        { key: "bookEntry" },
      );
    },
    (code, message) => {
      const fields = serverRangeErrors(
        code,
        t("bookReading.errors.pages", { from: reading.fromPage, to: reading.toPage }),
        t("bookReading.errors.readOn"),
      );
      if (fields) setErrors(fields);
      else setFailure(message);
      setRefused((count) => count + 1);
    },
  );

  // the button is disabled until the save is over
  useEffect(() => {
    if (!leave.current || busy) return;
    leave.current = false;
    button.current?.focus({ preventScroll: true });
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const result = check(filled());
    setErrors(result.errors);
    setFailure("");
    if (result.entry) save(result.entry);
    else setRefused((count) => count + 1);
  };

  return (
    <form ref={form} noValidate onSubmit={submit} className="flex scroll-mt-28 flex-col gap-4">
      <PageRangeFields
        draft={filled()}
        errors={errors}
        toRef={to}
        onChange={(change) => {
          setDraft((current) => ({ ...current, ...change }));
          setErrors({});
          setFailure("");
        }}
      />
      <div className="flex flex-wrap items-center gap-2">
        <Button
          ref={button}
          type="submit"
          variant="primary"
          className="pointer-coarse:min-h-11"
          disabled={busy}
        >
          {t("bookReading.add")}
        </Button>
        <FormError message={failure} />
      </div>
    </form>
  );
});
