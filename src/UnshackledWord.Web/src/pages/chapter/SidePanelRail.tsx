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

export interface SidePanelRailProps {
  mode: SidePanelMode;
  /**
   * `margin` (default, from 120rem): sticky head of the left margin. `inline` (below 120rem, where the content is
   * shown under each verse): the same heading, mode options and status in flow above the chapter text.
   */
  variant?: "margin" | "inline";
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
 * Head of the side panel: heading of the shown content, its options (TSK switches, edition, Daniel's text form, Satzbau
 * legend) and the loading / error status. The mode itself is chosen in `SidePanelModeToolbar` under the chapter title.
 */
export function SidePanelRail({
  mode,
  variant = "margin",
  status,
  onRetry,
  edition,
  lxxForm,
  tsk,
}: SidePanelRailProps) {
  const { t } = useTranslation();
  const heading =
    mode === "tsk"
      ? t("bible.sidePanel.headingTsk")
      : mode === "original"
        ? t("bible.sidePanel.headingOriginal")
        : mode === "syntax"
          ? t("bible.sidePanel.headingSyntax")
          : mode === "lxx"
            ? t("bible.sidePanel.headingLxx")
            : mode === "similar"
              ? t("bible.sidePanel.headingSimilar")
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
  return (
    <aside
      aria-label={t("bible.sidePanel.rail")}
      className={inline ? "mt-4 rounded-md border border-border bg-surface p-3" : "side-rail"}
    >
      <div
        className={
          inline
            ? "flex flex-col items-start gap-2 font-sans"
            : "side-rail-head flex flex-col items-end gap-2 bg-bg pb-2 font-sans"
        }
      >
        <h2 className={`text-sm font-medium text-fg-muted ${mode === "off" ? "sr-only" : ""}`}>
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
          <div className={`flex flex-wrap gap-x-4 gap-y-1 text-xs ${inline ? "" : "justify-end"}`}>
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
          <>
            <p className={`text-xs text-fg-muted ${inline ? "" : "text-end"}`}>
              {t("bible.sidePanel.syntax.source")}
            </p>
            <ul
              aria-label={t("bible.sidePanel.syntax.legend.label")}
              className={`flex flex-wrap gap-x-2 gap-y-1 text-xs text-fg-muted ${inline ? "" : "justify-end"}`}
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
            <SyntaxArcsToggle />
          </>
        )}
        {mode === "lxx" && (
          <p className={`text-xs text-fg-muted ${inline ? "" : "text-end"}`}>
            {t("bible.sidePanel.lxx.info")}
          </p>
        )}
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
          <p className={`text-xs text-fg-muted ${inline ? "" : "text-end"}`}>
            {t("bible.sidePanel.similar.info")}
          </p>
        )}
        <div role="status" className={`text-xs text-fg-muted ${inline ? "" : "text-end"}`}>
          {mode !== "off" && status === "loading" && t(`bible.sidePanel.loading${kind}`)}
          {mode !== "off" &&
            status === "empty" &&
            t(
              mode === "similar"
                ? "bible.sidePanel.emptyChapterSimilar"
                : "bible.sidePanel.emptyChapter",
            )}
          {mode === "tsk" &&
            status === "emptyHighlighted" &&
            t("bible.tskCuration.emptyHighlighted")}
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
          {t(`bible.sidePanel.announce.${mode}`)}
        </p>
      </div>
    </aside>
  );
}
