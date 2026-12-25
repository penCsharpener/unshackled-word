import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { chaptersOf } from "@/lib/bible/chapterRanges";
import { useBibleStructure } from "@/lib/bible/queries";
import { formatChapterList, parseChapterList } from "@/lib/printLayouts/chapterList";

/** Passed on while the typed list is wrong: the server refuses it with the code of this field. */
const INVALID = "?";

/** The chapters of an edition in which every verse starts a new line, typed as "Ps; Spr 10–29". */
export function VerseChaptersField({
  value,
  error,
  onChange,
}: {
  /** `chapterRanges` text. */
  value: string;
  /** Refusal of the server. */
  error: string;
  onChange: (value: string) => void;
}) {
  const { t, i18n } = useTranslation();
  const id = useId();
  const books = useBibleStructure().data;
  /** As typed; absent until then: the stored chapters. */
  const [text, setText] = useState<string>();
  /** A half typed name is no mistake yet. */
  const [left, setLeft] = useState(false);
  const parsed = text !== undefined && books ? parseChapterList(text, books) : undefined;
  const wrong =
    left && parsed && "unknown" in parsed
      ? t("printLayouts.verseChaptersUnknown", { part: parsed.unknown })
      : "";
  const count = chaptersOf(value).size;
  return (
    <div className="flex min-w-0 flex-col gap-1">
      <TextField
        required={false}
        size="sm"
        label={t("printLayouts.fields.versePerLineChapters")}
        value={text ?? (books ? formatChapterList(value, books, i18n.language) : "")}
        disabled={!books}
        invalid={!!wrong || !!error}
        aria-describedby={id}
        onChange={(next) => {
          setText(next);
          setLeft(false);
          const result = parseChapterList(next, books ?? []);
          onChange("value" in result ? result.value : INVALID);
        }}
        onBlur={() => setLeft(true)}
      />
      <div id={id} className="flex flex-col gap-1 text-sm">
        <p className="text-fg-muted">{t("printLayouts.help.versePerLineChapters")}</p>
        {count > 0 && (
          <p className="text-fg-muted">{t("printLayouts.verseChaptersCount", { count })}</p>
        )}
        <FormError message={wrong || error} />
      </div>
    </div>
  );
}
