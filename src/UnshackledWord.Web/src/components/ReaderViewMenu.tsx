import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { pageSize } from "@/lib/bible/bookLayout";
import {
  BOOK_LIMITS,
  BOOK_TEXTS,
  bookTextsOf,
  resetBookSettings,
  resetBookStage,
  setBookEdition,
  setBookGeometry,
  setBookStage,
  setBookText,
  shownBookText,
  useBookEdition,
  useBookGeometry,
  useBookStageSettings,
  useBookTextChoice,
} from "@/lib/bible/bookSettings";
import { chaptersOf, withChapter } from "@/lib/bible/chapterRanges";
import { setReaderView, useReaderView } from "@/lib/bible/readerView";
import {
  SPEAKER_SETTINGS,
  type SpeakerSetting,
  setSpeakerSetting,
  useSpeakerSetting,
} from "@/lib/bible/speakerSetting";
import { setActiveColorLayer, useActiveColorLayer } from "@/lib/colorLayers/choice";
import { useColorLayers } from "@/lib/colorLayers/queries";
import { geometryOf } from "@/lib/printLayouts/editionPages";
import { usePrintLayouts } from "@/lib/printLayouts/queries";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { Button } from "./Button";
import { Dialog } from "./Dialog";
import { HeaderMenu } from "./HeaderMenu";
import { Select, type SelectOption } from "./Select";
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
  disabled,
  onCommit,
}: {
  label: string;
  value: number;
  min: number;
  max: number;
  step: number;
  disabled?: boolean;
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
        disabled={disabled}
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

/** The open chapter: `id` as in `chapterRanges`. */
interface OpenChapter {
  id: number;
  name: string;
}

/** The printed editions on offer and the chosen one. */
function useEditions() {
  const chosen = useBookEdition();
  const list = usePrintLayouts();
  const editions = list.data?.filter((l) => l.state !== "rejected") ?? [];
  return { editions, edition: editions.find((l) => l.id === chosen), failed: list.isError };
}

/** "Seitenaufteilung": the free page or a printed edition. */
function EditionChoice() {
  const { t } = useTranslation();
  const { editions, edition, failed } = useEditions();
  return (
    <div className="flex flex-col gap-2 px-2 pb-1">
      <Select
        className="justify-between"
        label={t("bible.view.edition")}
        value={edition ? String(edition.id) : ""}
        options={[
          { value: "", label: t("bible.view.editionFree") },
          ...editions.map((l) => ({
            value: String(l.id),
            label:
              l.state === "proposed" ? t("bible.view.editionProposed", { name: l.name }) : l.name,
          })),
        ]}
        onChange={(value) => setBookEdition(value ? Number(value) : undefined)}
      />
      {failed && (
        <p role="alert" className="text-accent">
          {t("bible.view.editionsFailed")}
        </p>
      )}
    </div>
  );
}

/** Page and window of the book view (roadmap 0040). */
function BookSettings({ chapter }: { chapter?: OpenChapter }) {
  const texts = chapter ? bookTextsOf(Math.floor(chapter.id / 1000)) : BOOK_TEXTS;
  const text = shownBookText(useBookTextChoice(), texts);
  /** The page bar has no room for the choice there. */
  const phone = useMediaQuery("(width < 48rem)");
  const { t, i18n } = useTranslation();
  const own = useBookGeometry();
  /** A printed edition brings its own page: the reader's page settings do not apply. */
  const { edition } = useEditions();
  const geometry = edition ? geometryOf(edition) : own;
  const fixed = edition !== undefined;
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
    // biome-ignore lint/a11y/useSemanticElements: a labelled group inside a dialog, not a form fieldset
    <div
      key={resets}
      role="group"
      aria-label={t("bible.view.settings")}
      className="flex flex-col gap-3"
    >
      {phone && (
        <Select
          className="justify-between"
          label={t("bible.book.text.label")}
          value={text}
          options={texts.map((key) => ({ value: key, label: t(`bible.book.text.${key}`) }))}
          onChange={(value) => {
            const key = texts.find((k) => k === value);
            if (key && key !== text) setBookText(key);
          }}
        />
      )}
      <Select
        className="justify-between"
        label={t("bible.view.maxPages")}
        value={String(stage.maxPages)}
        options={COUNTS}
        onChange={(value) => setBookStage({ maxPages: value === "1" ? 1 : 2 })}
      />
      {fixed && <p className="text-fg-muted">{t("bible.view.editionFixed")}</p>}
      <Select
        className="justify-between"
        disabled={fixed}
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
        disabled={fixed}
        onCommit={(value) => setBookGeometry({ linesPerColumn: value })}
      />
      <NumberSetting
        label={t("bible.view.columnWidth", columnWidth)}
        value={geometry.columnWidth}
        {...columnWidth}
        step={0.5}
        disabled={fixed}
        onCommit={(value) => setBookGeometry({ columnWidth: value })}
      />
      <Switch
        checked={geometry.versePerLine}
        disabled={fixed}
        onCheckedChange={(versePerLine) => setBookGeometry({ versePerLine })}
      >
        {t("bible.view.versePerLine")}
      </Switch>
      {chapter && !geometry.versePerLine && (
        <Switch
          checked={chaptersOf(geometry.versePerLineChapters).has(chapter.id)}
          disabled={fixed}
          onCheckedChange={(on) =>
            setBookGeometry({
              versePerLineChapters: withChapter(geometry.versePerLineChapters, chapter.id, on),
            })
          }
        >
          <span className="text-left">
            {t("bible.view.versePerLineChapter", { chapter: chapter.name })}
          </span>
        </Switch>
      )}
      <Switch
        checked={geometry.chapterInMargin}
        disabled={fixed}
        onCheckedChange={(chapterInMargin) => setBookGeometry({ chapterInMargin })}
      >
        {t("bible.view.chapterInMargin")}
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
          // with an edition only what can be seen is reset: the free page stays as it was
          if (fixed) resetBookStage();
          else resetBookSettings();
          setResets((n) => n + 1);
        }}
      >
        {t("bible.view.reset")}
      </Button>
    </div>
  );
}

/** One choice for the colours: off, speakers or a colour layer (roadmap 0044), never both. */
function ColorChoice() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const speakers = useSpeakerSetting();
  const active = useActiveColorLayer();
  const query = useColorLayers();
  /** The caller's own first. */
  const layers = [...(query.data ?? [])].sort((a, b) => Number(b.mine) - Number(a.mine));
  const value = active === undefined ? speakers : `layer:${active}`;
  const group = t("bible.colorTags.option");
  const options: SelectOption[] = [
    ...SPEAKER_SETTINGS.map((key) => ({ value: key, label: t(`bible.speakers.${key}`) })),
    ...layers.map((l) => ({ value: `layer:${l.id}`, label: l.name, group })),
  ];
  // the chosen layer is not loaded (yet): the field must not claim another choice
  if (!options.some((o) => o.value === value)) options.push({ value, label: "…", group });
  if (query.isSuccess && layers.length === 0)
    options.push({ value: "new", label: t("bible.colorTags.create"), group });
  return (
    <div className="mt-1 flex flex-col border-t border-border px-2 pt-3 pb-1">
      <Select
        className="justify-between"
        label={t("bible.colorTags.section")}
        value={value}
        options={options}
        onChange={(next) => {
          if (next === "new") navigate("/color-layers");
          else if (next.startsWith("layer:")) setActiveColorLayer(Number(next.slice(6)));
          else {
            setActiveColorLayer(undefined);
            setSpeakerSetting(next as SpeakerSetting);
          }
        }}
      />
    </div>
  );
}

/**
 * Header menu "Aa" of the reader: running text or book (with its page division) and the colours. Everything else of
 * the book view is in a centred dialog. Reads and stores `uw.reader.view`, `uw.reader.speakers`,
 * `uw.reader.colorLayer`, `uw.book.text`, `uw.book.geometry` and `uw.book.stage` itself.
 */
export function ReaderViewMenu({ chapter }: { chapter?: OpenChapter }) {
  const { t } = useTranslation();
  const view = useReaderView();
  const [settings, setSettings] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  return (
    <div ref={root} className="shrink-0">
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
        footer={(close) => (
          <>
            {view === "book" && <EditionChoice />}
            <ColorChoice />
            {view === "book" && (
              <Button
                variant="ghost"
                size="sm"
                className="justify-start!"
                onClick={() => {
                  // the dialog gives the focus back to what had it: the trigger, not this vanishing entry
                  root.current?.querySelector<HTMLElement>("[aria-haspopup]")?.focus();
                  close();
                  setSettings(true);
                }}
              >
                {t("bible.view.moreSettings")}
              </Button>
            )}
          </>
        )}
        dialog
        panelClassName="reader-view-menu"
      />
      <Dialog open={settings} onClose={() => setSettings(false)} title={t("bible.view.settings")}>
        <BookSettings chapter={chapter} />
      </Dialog>
    </div>
  );
}
