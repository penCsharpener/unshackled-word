import {
  type FormEvent,
  memo,
  type ReactNode,
  useCallback,
  useMemo,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { MARK_KINDS, type MarkKind, type TagColor } from "@/lib/bible/colorShapes";
import { findLookalike, hasMark, marksOf, NO_MARKS } from "@/lib/colorLayers/marks";
import type { ColorMarks, ColorStyle } from "@/lib/colorLayers/types";
import { Button } from "./Button";
import { ColorPalettePicker } from "./ColorPalettePicker";
import { ColorStyleSample } from "./ColorStyleSample";
import { FormError } from "./FormError";
import { Switch } from "./Switch";
import { TextField } from "./TextField";

export interface ColorStyleDraft {
  name: string;
  marks: ColorMarks;
}

export interface ColorStyleFormProps {
  /** The style to change; without it the form is empty. */
  colorStyle?: ColorStyle;
  /** All styles of the layer, for the notice about styles that look alike. */
  styles: readonly ColorStyle[];
  onSave: (draft: ColorStyleDraft) => void;
  onCancel: () => void;
  saving?: boolean;
  /** Why the last save failed. */
  error?: string;
  /** False where the surrounding dialog already has the title. */
  heading?: boolean;
}

/** Meaning and marks of a style with a live sample (roadmap 0044). The draft stays in here until it is saved. */
export function ColorStyleForm({
  colorStyle: style,
  styles,
  onSave,
  onCancel,
  saving = false,
  error = "",
  heading = true,
}: ColorStyleFormProps) {
  const { t } = useTranslation();
  const [name, setName] = useState(style?.name ?? "");
  const [marks, setMarks] = useState<ColorMarks>(() => (style ? marksOf(style) : NO_MARKS));
  const [problem, setProblem] = useState("");
  // a mark that is switched on gets the colour chosen last
  const lastColor = useRef<TagColor>("yellow");

  const setColor = useCallback((kind: MarkKind, color: TagColor | undefined) => {
    if (color) lastColor.current = color;
    setMarks((current) => ({
      ...current,
      [kind]: color,
      ...(kind === "quotes" && !color ? { quotesDouble: false } : {}),
    }));
  }, []);
  const toggle = useCallback(
    (kind: MarkKind, on: boolean) => setColor(kind, on ? lastColor.current : undefined),
    [setColor],
  );
  const alike = useMemo(
    () =>
      findLookalike(
        marks,
        styles.filter((other) => other.id !== style?.id),
      ),
    [marks, styles, style],
  );

  function submit(event: FormEvent) {
    event.preventDefault();
    const meaning = name.trim();
    const missing = !meaning ? "nameMissing" : !hasMark(marks) ? "markMissing" : undefined;
    setProblem(missing ? t(`colorLayers.style.${missing}`) : "");
    if (!missing) onSave({ name: meaning, marks });
  }

  return (
    <form
      noValidate
      onSubmit={submit}
      aria-label={t(style ? "colorLayers.style.editTitle" : "colorLayers.style.newTitle")}
      className="flex flex-col gap-4 rounded-lg border border-accent bg-surface p-4"
    >
      {heading && (
        <h3 className="text-lg font-semibold">
          {t(style ? "colorLayers.style.editTitle" : "colorLayers.style.newTitle")}
        </h3>
      )}
      <TextField
        label={t("colorLayers.style.name")}
        value={name}
        onChange={setName}
        maxLength={60}
        autoComplete="off"
        className="md:max-w-md"
      />
      <fieldset>
        <legend className="pb-1 text-sm font-medium">{t("colorLayers.style.marks")}</legend>
        {MARK_KINDS.map((kind) => (
          <MarkRow key={kind} kind={kind} color={marks[kind]} onToggle={toggle} onColor={setColor}>
            {kind === "quotes" && marks.quotes && (
              <Switch
                checked={marks.quotesDouble}
                onCheckedChange={(quotesDouble) => setMarks((m) => ({ ...m, quotesDouble }))}
                className="mt-1 text-sm"
              >
                {t("colorLayers.style.quotesDouble")}
              </Switch>
            )}
          </MarkRow>
        ))}
        {(["bold", "italic"] as const).map((kind) => (
          <div key={kind} className="flex min-h-14 items-center border-t border-border py-1.5">
            <Switch
              checked={marks[kind]}
              onCheckedChange={(on) => setMarks((m) => ({ ...m, [kind]: on }))}
            >
              {t(`colorLayers.marks.${kind}`)}
            </Switch>
          </div>
        ))}
      </fieldset>
      <div className="flex flex-col gap-1">
        <p className="text-sm font-medium">{t("colorLayers.style.sample")}</p>
        <ColorStyleSample marks={marks} variant="lines" />
      </div>
      <p role="status" className="text-sm empty:hidden">
        {alike &&
          t(
            alike.differs === "nothing"
              ? "colorLayers.style.sameLook"
              : "colorLayers.style.colorOnly",
            { name: alike.style.name },
          )}
      </p>
      <FormError message={problem || error} />
      <div className="flex flex-wrap gap-2">
        <Button type="submit" variant="primary" disabled={saving}>
          {t("colorLayers.save")}
        </Button>
        <Button disabled={saving} onClick={onCancel}>
          {t("colorLayers.cancel")}
        </Button>
      </div>
    </form>
  );
}

interface MarkRowProps {
  kind: MarkKind;
  color?: TagColor;
  onToggle: (kind: MarkKind, on: boolean) => void;
  onColor: (kind: MarkKind, color: TagColor) => void;
  children?: ReactNode;
}

/** One kind of mark: on or off, and its colour. */
const MarkRow = memo(function MarkRow({ kind, color, onToggle, onColor, children }: MarkRowProps) {
  const { t } = useTranslation();
  const label = t(`colorLayers.marks.${kind}`);
  const choose = useCallback((next: TagColor) => onColor(kind, next), [kind, onColor]);
  return (
    <div className="grid min-h-14 items-center gap-x-4 gap-y-1 border-t border-border py-1.5 md:grid-cols-4">
      <Switch checked={color !== undefined} onCheckedChange={(on) => onToggle(kind, on)}>
        {label}
      </Switch>
      {color && (
        <div className="min-w-0 md:col-span-3">
          <ColorPalettePicker
            label={label}
            tone={kind === "background" ? "fill" : "line"}
            value={color}
            onChange={choose}
          />
          {children}
        </div>
      )}
    </div>
  );
});
