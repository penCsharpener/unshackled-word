import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { pageSize } from "@/lib/bible/bookLayout";
import {
  BOOK_LIMITS,
  resetBookSettings,
  setBookGeometry,
  setBookStage,
  useBookGeometry,
  useBookStageSettings,
} from "@/lib/bible/bookSettings";
import { setReaderView, useReaderView } from "@/lib/bible/readerView";
import { Button } from "./Button";
import { HeaderMenu } from "./HeaderMenu";
import { Select } from "./Select";
import { Switch } from "./Switch";
import { TextField } from "./TextField";

const VIEWS = ["flow", "book"] as const;

/** A typed number is taken over after this pause, on leaving the field or with Enter. */
export const SETTLE_MS = 600;

const COUNTS = [
  { value: "1", label: "1" },
  { value: "2", label: "2" },
];

/**
 * A number with a range: typing renders only this field. A value out of range (or a fraction where `step` is 1) is
 * reported at the field and not taken over, so the last valid one stays.
 */
function NumberSetting({
  label,
  value,
  min,
  max,
  step,
  onCommit,
}: {
  label: string;
  value: number;
  min: number;
  max: number;
  step: number;
  onCommit: (value: number) => void;
}) {
  const { t, i18n } = useTranslation();
  const [draft, setDraft] = useState(String(value));
  const [invalid, setInvalid] = useState(false);
  const [seen, setSeen] = useState(value);
  if (seen !== value) {
    setSeen(value);
    // changed from outside (columns): the field follows
    if (Number(draft) !== value) setDraft(String(value));
    setInvalid(false);
  }
  const pending = useRef<{ timer: number; text: string }>(undefined);
  const commit = useRef(onCommit);
  commit.current = onCommit;

  const settle = () => {
    if (!pending.current) return;
    const { timer, text } = pending.current;
    pending.current = undefined;
    window.clearTimeout(timer);
    const number = text.trim() === "" ? Number.NaN : Number(text);
    const valid = number >= min && number <= max && (step !== 1 || Number.isInteger(number));
    setInvalid(!valid);
    if (valid) commit.current(number);
  };
  const latest = useRef(settle);
  latest.current = settle;
  // the menu may close before the pause is over
  useEffect(() => () => latest.current(), []);

  return (
    <div className="flex flex-col gap-1">
      <TextField
        label={label}
        type="number"
        inputMode={step === 1 ? "numeric" : "decimal"}
        size="sm"
        min={min}
        max={max}
        step={step}
        value={draft}
        invalid={invalid}
        onChange={(text) => {
          setDraft(text);
          window.clearTimeout(pending.current?.timer);
          pending.current = { text, timer: window.setTimeout(() => latest.current(), SETTLE_MS) };
        }}
        onBlur={() => latest.current()}
        onKeyDown={(event) => {
          if (event.key === "Enter") latest.current();
        }}
      />
      {invalid && (
        <p role="alert" className="text-accent">
          {t("bible.view.outOfRange", {
            min,
            max,
            value: value.toLocaleString(i18n.language),
          })}
        </p>
      )}
    </div>
  );
}

/** Page and window of the book view (roadmap 0040). */
function BookSettings() {
  const { t, i18n } = useTranslation();
  const geometry = useBookGeometry();
  const stage = useBookStageSettings();
  /** A reset also throws away what stands in the fields. */
  const [resets, setResets] = useState(0);
  const size = pageSize(geometry);
  const ratio = (size.width / size.height).toLocaleString(i18n.language, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
  const { linesPerColumn, columnWidth, minFont } = BOOK_LIMITS;
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group inside a popover, not a form fieldset
    <div
      key={resets}
      role="group"
      aria-label={t("bible.view.settings")}
      className="mt-1 flex flex-col gap-3 border-t border-border px-2 pt-3 pb-1"
    >
      <Select
        className="justify-between"
        label={t("bible.view.maxPages")}
        value={String(stage.maxPages)}
        options={COUNTS}
        onChange={(value) => setBookStage({ maxPages: value === "1" ? 1 : 2 })}
      />
      <Select
        className="justify-between"
        label={t("bible.view.columns")}
        value={String(geometry.columns)}
        options={COUNTS}
        onChange={(value) => setBookGeometry({ columns: value === "1" ? 1 : 2 })}
      />
      <NumberSetting
        label={t("bible.view.lines", linesPerColumn)}
        value={geometry.linesPerColumn}
        {...linesPerColumn}
        step={1}
        onCommit={(value) => setBookGeometry({ linesPerColumn: value })}
      />
      <NumberSetting
        label={t("bible.view.columnWidth", columnWidth)}
        value={geometry.columnWidth}
        {...columnWidth}
        step={0.5}
        onCommit={(value) => setBookGeometry({ columnWidth: value })}
      />
      <Switch
        checked={geometry.versePerLine}
        onCheckedChange={(versePerLine) => setBookGeometry({ versePerLine })}
      >
        {t("bible.view.versePerLine")}
      </Switch>
      <NumberSetting
        label={t("bible.view.minFont", minFont)}
        value={stage.minFont}
        {...minFont}
        step={1}
        onCommit={(value) => setBookStage({ minFont: value })}
      />
      <p className="text-fg-muted">{t("bible.view.ratio", { ratio })}</p>
      <Button
        variant="secondary"
        size="sm"
        onClick={() => {
          resetBookSettings();
          setResets((n) => n + 1);
        }}
      >
        {t("bible.view.reset")}
      </Button>
    </div>
  );
}

/**
 * Header menu "Aa" of the reader: running text or book, and in the book view its page settings. Reads and stores
 * `uw.reader.view`, `uw.book.geometry` and `uw.book.stage` itself.
 */
export function ReaderViewMenu() {
  const { t } = useTranslation();
  const view = useReaderView();
  return (
    <HeaderMenu
      label={t("bible.view.menu")}
      triggerClassName="shrink-0 whitespace-nowrap font-semibold max-md:px-1!"
      trigger="Aa"
      items={VIEWS.map((key) => ({
        key,
        label: t(`bible.view.${key}`),
        role: "menuitemradio" as const,
        checked: view === key,
        onSelect: () => setReaderView(key),
      }))}
      footer={view === "book" ? () => <BookSettings /> : undefined}
      dialog={view === "book"}
      panelClassName={view === "book" ? "book-settings" : undefined}
    />
  );
}
