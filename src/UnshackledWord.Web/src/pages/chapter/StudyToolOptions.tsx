import { useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Select } from "@/components/Select";
import { Switch } from "@/components/Switch";
import type { LxxForm } from "@/lib/bible/lxx";
import type { SidePanelMode } from "@/lib/bible/sidePanel";
import { SYNTAX_ARC_MODES, setSyntaxArcMode, useSyntaxArcMode } from "@/lib/bible/syntaxArcs";

/** "Bögen" toggle of the Satzbau legend; subscribes to the arcs store itself so a flip never re-renders the page. */
function SyntaxArcsToggle() {
  const { t } = useTranslation();
  const mode = useSyntaxArcMode();
  return (
    <fieldset className="flex gap-1">
      <legend className="sr-only">{t("bible.sidePanel.syntax.arcs.group")}</legend>
      {SYNTAX_ARC_MODES.map((value) => (
        <Button
          key={value}
          variant="secondary"
          size="sm"
          aria-pressed={mode === value}
          onClick={() => setSyntaxArcMode(value)}
        >
          {t(`bible.sidePanel.syntax.arcs.${value}`)}
        </Button>
      ))}
    </fieldset>
  );
}

/**
 * Source and legend of the Satzbau highlights behind a button. They lie over the text below the head instead of
 * standing in it, so the head is as high as the heads of the other tools and the German text does not move on a tab change.
 */
function SyntaxLegend() {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  // A click or tap outside closes the legend, like the other popovers of the reader
  useEffect(() => {
    if (!open) return;
    const onPointerDown = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    document.addEventListener("pointerdown", onPointerDown);
    return () => document.removeEventListener("pointerdown", onPointerDown);
  }, [open]);
  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: Escape closes the legend from inside it, the button is the control
    <div
      ref={root}
      className="relative"
      onKeyDown={(event) => {
        if (event.key === "Escape" && open) {
          event.stopPropagation();
          setOpen(false);
        }
      }}
    >
      <Button
        variant="secondary"
        size="sm"
        aria-expanded={open}
        aria-controls={open ? id : undefined}
        onClick={() => setOpen((value) => !value)}
      >
        {t("bible.sidePanel.syntax.legend.toggle")}
      </Button>
      {open && (
        <div
          id={id}
          className="absolute top-full left-0 z-20 mt-1 flex w-max max-w-72 flex-col gap-2 rounded-md border border-border bg-surface p-2 text-xs text-fg-muted shadow-lg"
        >
          <p>{t("bible.sidePanel.syntax.source")}</p>
          <ul
            aria-label={t("bible.sidePanel.syntax.legend.label")}
            className="flex flex-wrap gap-x-2 gap-y-1"
          >
            <li className="rounded-md bg-mark-linked px-1 text-fg outline-2 outline-offset-1 outline-accent">
              {t("bible.sidePanel.syntax.legend.self")}
            </li>
            <li className="rounded-md bg-mark-same px-1 text-fg underline decoration-solid decoration-2 underline-offset-4">
              {t("bible.sidePanel.syntax.legend.head")}
            </li>
            <li className="rounded-md bg-mark-related px-1 text-fg underline decoration-dotted decoration-2 underline-offset-4">
              {t("bible.sidePanel.syntax.legend.dependent")}
            </li>
            <li className="rounded-md bg-mark-link px-1 text-fg underline decoration-dashed decoration-2 underline-offset-4">
              {t("bible.sidePanel.syntax.legend.referent")}
            </li>
          </ul>
        </div>
      )}
    </div>
  );
}

export interface StudyToolOptionsProps {
  mode: SidePanelMode;
  /** `original` in the book view with the original text on its pages: the content is the German text. */
  german?: boolean;
  /**
   * `column` (default): below the tabs of a side column, which name the content. `inline` (where the content is shown
   * under each verse): the same with a visible heading, in flow above the chapter text.
   */
  variant?: "column" | "inline";
  /** state of the data behind the current mode; `emptyHighlighted`: "Nur hervorgehobene" is on and none are in the chapter */
  status: "idle" | "loading" | "error" | "empty" | "emptyHighlighted";
  onRetry: () => void;
  /** TSK header switches (roadmap 0024.3f), shown in `tsk` mode. */
  /** Edition filter (roadmap 0025.6f), shown in `original` mode; `disabled` in OT chapters (Hebrew/Aramaic). */
  edition?: {
    value: string | null;
    /** main edition codes in catalog order */
    codes: readonly string[];
    onChange: (value: string | null) => void;
    disabled: boolean;
  };
  /** Daniel's text form toggle Old Greek / Theodotion, shown in `lxx` mode; only passed in Daniel. */
  lxxForm?: { value: LxxForm; onChange: (value: LxxForm) => void };
  tsk?: {
    onlyHighlighted: boolean;
    onOnlyHighlightedChange: (value: boolean) => void;
    /** Edit mode (clicking a link opens its editor); only passed for logged-in users. */
    edit?: { checked: boolean; onChange: (value: boolean) => void };
    /** Curate mode "Ausgeblendete zeigen"; only passed for Admin/Maintainer. */
    curate?: { checked: boolean; onChange: (value: boolean) => void };
    /** Link mode "Verknüpfen" (roadmap 0024.5f); only passed for Admin/Maintainer. */
    link?: { checked: boolean; onChange: (value: boolean) => void };
  };
}

/**
 * Content of a study tool head: heading of the tool, its options (TSK switches, edition, Daniel's text form, Satzbau
 * legend) and the loading / error status. Which tool shows is decided elsewhere (tabs of `ReaderColumns`, switches, dock); `StudyToolHead` feeds this.
 */
export function StudyToolOptions({
  mode,
  variant = "column",
  german = false,
  status,
  onRetry,
  edition,
  lxxForm,
  tsk,
}: StudyToolOptionsProps) {
  const { t } = useTranslation();
  const heading =
    mode === "tsk"
      ? t("bible.sidePanel.headingTsk")
      : mode === "original"
        ? t(german ? "bible.sidePanel.headingGerman" : "bible.sidePanel.headingOriginal")
        : mode === "syntax"
          ? t("bible.sidePanel.headingSyntax")
          : mode === "lxx"
            ? t("bible.sidePanel.headingLxx")
            : mode === "similar"
              ? t("bible.sidePanel.headingSimilar")
              : mode === "places"
                ? t("bible.sidePanel.headingPlaces")
                : "";
  const kind =
    mode === "original"
      ? "Original"
      : mode === "syntax"
        ? "Syntax"
        : mode === "lxx"
          ? "Lxx"
          : mode === "similar"
            ? "Similar"
            : "Tsk";

  const inline = variant === "inline";
  const content = (
    <div className="flex flex-col items-start gap-2 font-sans">
      <h2 className={inline && mode !== "off" ? "text-sm font-medium text-fg-muted" : "sr-only"}>
        {heading || t("bible.sidePanel.rail")}
      </h2>
      {mode === "original" && edition && (
        <div
          title={
            edition.disabled
              ? t("bible.sidePanel.edition.disabledOt")
              : t("bible.sidePanel.edition.info")
          }
        >
          <Select
            label={t("bible.sidePanel.edition.label")}
            value={edition.value ?? ""}
            disabled={edition.disabled}
            onChange={(value) => edition.onChange(value || null)}
            options={[
              { value: "", label: t("bible.sidePanel.edition.all") },
              ...edition.codes.map((code) => ({ value: code, label: code })),
            ]}
          />
        </div>
      )}
      {mode === "tsk" && tsk && (
        <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs">
          {tsk.edit && (
            <Switch checked={tsk.edit.checked} onCheckedChange={tsk.edit.onChange}>
              {t("bible.tskCuration.editMode")}
            </Switch>
          )}
          <Switch checked={tsk.onlyHighlighted} onCheckedChange={tsk.onOnlyHighlightedChange}>
            {t("bible.tskCuration.onlyHighlighted")}
          </Switch>
          {tsk.curate && (
            <Switch checked={tsk.curate.checked} onCheckedChange={tsk.curate.onChange}>
              {t("bible.tskCuration.showHidden")}
            </Switch>
          )}
          {tsk.link && (
            <Switch checked={tsk.link.checked} onCheckedChange={tsk.link.onChange}>
              {t("bible.tskLink.toggle")}
            </Switch>
          )}
        </div>
      )}
      {mode === "syntax" && (
        <div className="flex flex-wrap items-center gap-2">
          <SyntaxLegend />
          <SyntaxArcsToggle />
        </div>
      )}
      {mode === "lxx" && <p className="text-xs text-fg-muted">{t("bible.sidePanel.lxx.info")}</p>}
      {mode === "lxx" && lxxForm && (
        <fieldset className="flex gap-1">
          <legend className="sr-only">{t("bible.sidePanel.lxx.form.group")}</legend>
          {(["og", "th"] as const).map((value) => (
            <Button
              key={value}
              variant="secondary"
              size="sm"
              aria-pressed={lxxForm.value === value}
              onClick={() => lxxForm.onChange(value)}
            >
              {t(`bible.sidePanel.lxx.form.${value}`)}
            </Button>
          ))}
        </fieldset>
      )}
      {mode === "similar" && (
        <p className="text-xs text-fg-muted">{t("bible.sidePanel.similar.info")}</p>
      )}
      <div role="status" className="text-xs text-fg-muted">
        {mode !== "off" && status === "loading" && t(`bible.sidePanel.loading${kind}`)}
        {mode !== "off" &&
          status === "empty" &&
          t(
            mode === "similar"
              ? "bible.sidePanel.emptyChapterSimilar"
              : "bible.sidePanel.emptyChapter",
          )}
        {mode === "tsk" && status === "emptyHighlighted" && t("bible.tskCuration.emptyHighlighted")}
      </div>
      {mode !== "off" && status === "error" && (
        <div role="alert" className="flex items-center gap-2 text-xs">
          <span>{t(`bible.sidePanel.error${kind}`)}</span>
          <Button variant="ghost" size="sm" onClick={onRetry}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      <p role="status" className="sr-only">
        {t(`bible.sidePanel.announce.${german ? "german" : mode}`)}
      </p>
    </div>
  );
  if (!inline) return content;
  return (
    <aside
      aria-label={t("bible.sidePanel.rail")}
      className="mt-4 rounded-md border border-border bg-surface p-3"
    >
      {content}
    </aside>
  );
}
