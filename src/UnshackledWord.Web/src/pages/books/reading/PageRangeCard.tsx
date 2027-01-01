import { type FormEvent, memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { mayUse, page } from "@/lib/readings/rules";
import type { Reading } from "@/lib/readings/types";
import type { ReadingActions } from "./useReadingActions";

/** "Meine Seiten": the reader's own range, for example without the index. */
export const PageRangeCard = memo(function PageRangeCard({
  reading,
  change,
  busy,
}: {
  reading: Reading;
  change: ReadingActions["change"];
  busy: boolean;
}) {
  const { t } = useTranslation();
  const { fromPage, toPage, book } = reading;
  const [draft, setDraft] = useState<{ from: string; to: string } | null>(null);
  const [error, setError] = useState("");
  const open = useRef<HTMLButtonElement>(null);
  const wasOpen = useRef(false);
  const editing = draft !== null;

  useEffect(() => {
    if (wasOpen.current && !editing) open.current?.focus();
    wasOpen.current = editing;
  }, [editing]);
  // saved: the new range is there
  // biome-ignore lint/correctness/useExhaustiveDependencies: closes on a new range only
  useEffect(() => setDraft(null), [fromPage, toPage]);

  const whole = fromPage === book.firstPage && toPage === book.lastPage;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!draft) return;
    const from = page(draft.from);
    const to = page(draft.to);
    const inLibrary = { from: book.firstPage, to: book.lastPage };
    if (from === null || to === null) return setError(t("bookReading.errors.pageDigits"));
    if (to < from) return setError(t("bookReading.errors.order"));
    if (!mayUse({ from, to }, inLibrary, { from: fromPage, to: toPage }))
      return setError(t("bookReading.errors.bookPages", inLibrary));
    setError("");
    if (from === fromPage && to === toPage) return setDraft(null);
    change(reading, { fromPage: from, toPage: to }, t("bookReading.rangeSaved"), null);
  };

  return (
    <section className="flex flex-col gap-3 rounded-lg border border-border bg-surface p-4">
      <h2 className="text-lg font-semibold">{t("bookReading.myPages")}</h2>
      {draft ? (
        <form noValidate onSubmit={submit} className="flex flex-col gap-3">
          <p className="text-sm text-fg-muted">{t("bookReading.rangeHelp")}</p>
          <div className="grid grid-cols-2 items-start gap-4">
            {(["from", "to"] as const).map((name) => (
              <TextField
                key={name}
                required={false}
                autoFocus={name === "from"}
                inputMode="numeric"
                enterKeyHint="done"
                maxLength={5}
                className="w-full min-w-0"
                label={t(`bookReading.${name}`)}
                value={draft[name]}
                invalid={!!error}
                onChange={(value) => {
                  setDraft({ ...draft, [name]: value });
                  setError("");
                }}
              />
            ))}
          </div>
          <FormError message={error} />
          <div className="flex flex-wrap gap-2">
            <Button
              className="pointer-coarse:min-h-11"
              type="submit"
              variant="primary"
              disabled={busy}
            >
              {t("bookReading.saveRange")}
            </Button>
            <Button
              className="pointer-coarse:min-h-11"
              variant="ghost"
              onClick={() => setDraft(null)}
            >
              {t("bookReading.cancel")}
            </Button>
          </div>
        </form>
      ) : (
        <>
          <div>
            <p>{t("bookReading.pageRange", { from: fromPage, to: toPage })}</p>
            <p className="text-sm text-fg-muted">
              {whole
                ? t("bookReading.wholeBook")
                : t("bookReading.libraryPages", { from: book.firstPage, to: book.lastPage })}
            </p>
          </div>
          <Button
            ref={open}
            className="pointer-coarse:min-h-11 self-start"
            onClick={() => {
              setError("");
              setDraft({ from: String(fromPage), to: String(toPage) });
            }}
          >
            {t("bookReading.changePages")}
          </Button>
        </>
      )}
    </section>
  );
});
