import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type KeyboardEvent, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ColorStyleForm } from "@/components/ColorStyleForm";
import { ColorStylePicker } from "@/components/ColorStylePicker";
import { Dialog } from "@/components/Dialog";
import { useAuth } from "@/lib/auth/AuthContext";
import type { VerseWords } from "@/lib/bible/types";
import { colorLayerApi } from "@/lib/colorLayers/api";
import { setActiveColorLayer, useActiveColorLayer } from "@/lib/colorLayers/choice";
import { colorErrorMessage } from "@/lib/colorLayers/errors";
import { lastStyleFirst } from "@/lib/colorLayers/lastStyle";
import { keepColorLayer, useColorLayers } from "@/lib/colorLayers/queries";
import { selectionPositions } from "@/lib/colorLayers/selection";
import { type TaggedChapter, useColorTagWrites } from "@/lib/colorLayers/writes";
import type { WordSelection } from "@/lib/notes/selection";
import { ColorLayerDialog } from "../colorLayers/ColorLayerDialog";

export interface ColorTagActionProps {
  selection: WordSelection;
  verses: readonly VerseWords[];
  chapter: TaggedChapter;
  level: number;
  /** The tag is saved: the selection goes. */
  onDone: () => void;
  /**
   * On a page of the book: the popup lies over the whole window, not inside the page, which is moved by a transform and
   * clips what leaves it.
   */
  floating?: boolean;
}

/**
 * Puts the floating popup under its button, inside the window. The bottom sheet of a narrow window goes to the top if the
 * selection would be under it: a page of the book cannot be scrolled clear of it.
 */
function placeFloating(element: HTMLElement, anchor: DOMRect | undefined) {
  if (!anchor) return;
  const { clientWidth, clientHeight } = document.documentElement;
  if (window.matchMedia?.("(width < 80rem)").matches) {
    const under = anchor.bottom > clientHeight - element.offsetHeight;
    element.style.top = under ? "0px" : "";
    element.style.bottom = under ? "auto" : "";
    return;
  }
  const { offsetWidth, offsetHeight } = element;
  const below = anchor.bottom + offsetHeight <= clientHeight;
  element.style.left = `${Math.max(0, Math.min(anchor.left, clientWidth - offsetWidth))}px`;
  element.style.top = `${below ? anchor.bottom : Math.max(0, anchor.top - offsetHeight)}px`;
}

/** "Farbe" under a selection (roadmap 0044.6f): the styles of the own layer in use, a sheet at the bottom below 80rem. */
export function ColorTagAction({
  selection,
  verses,
  chapter,
  level,
  onDone,
  floating,
}: ColorTagActionProps) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const userId = useAuth().user?.userId ?? null;
  const layerId = useActiveColorLayer();
  const layers = useColorLayers();
  const own = layers.data?.filter((l) => l.mine) ?? [];
  const layer = own.find((l) => l.id === layerId);
  const writes = useColorTagWrites(chapter, level);
  const [open, setOpen] = useState(false);
  const [dialog, setDialog] = useState<"layer" | "style">();
  const [busy, setBusy] = useState(false);
  const panel = useRef<HTMLSpanElement>(null);
  const trigger = useRef<HTMLSpanElement>(null);

  // the popup takes the focus; the sheet must not cover the selection, a popup must not leave the window
  // biome-ignore lint/correctness/useExhaustiveDependencies: another content of the popup is measured again
  useLayoutEffect(() => {
    const element = panel.current;
    if (!open || !element) return;
    element.querySelector("button")?.focus({ preventScroll: true });
    const anchor = trigger.current?.getBoundingClientRect();
    if (floating) placeFloating(element, anchor);
    const box = element.getBoundingClientRect();
    if (getComputedStyle(element).position === "fixed") {
      if (!floating && anchor && anchor.bottom > box.top) {
        window.scrollBy({ top: anchor.bottom - box.top });
      }
    } else if (!floating) {
      const over = box.right - document.documentElement.clientWidth;
      element.style.translate = over > 0 ? `${-over}px` : "";
    }
  }, [open, layer?.id]);

  async function apply(styleId: number, into = layer?.id) {
    if (into === undefined) return;
    setBusy(true);
    const saved = await writes.create(into, styleId, selectionPositions(selection, verses));
    setBusy(false);
    if (saved) onDone();
  }

  const createStyle = useMutation({
    mutationFn: ({
      id,
      body,
    }: {
      id: number;
      body: Parameters<typeof colorLayerApi.createStyle>[1];
    }) => colorLayerApi.createStyle(id, body),
    onSuccess: (saved) => {
      const known = new Set(layer?.styles.map((s) => s.id));
      keepColorLayer(client, saved, userId);
      setDialog(undefined);
      const added = saved.styles.find((s) => !known.has(s.id));
      if (added) void apply(added.id, saved.id);
    },
  });

  function onEscape(event: KeyboardEvent) {
    if (event.key !== "Escape" || !open || dialog) return;
    event.stopPropagation();
    setOpen(false);
    trigger.current?.querySelector("button")?.focus();
  }

  const popup = (
    <span
      ref={panel}
      className={`${floating ? "fixed" : "absolute start-0 top-full mt-1"} z-40 block max-h-80 w-64 overflow-y-auto whitespace-normal rounded-md border border-border bg-surface p-1 shadow-lg max-xl:fixed max-xl:inset-x-0 max-xl:top-auto max-xl:bottom-0 max-xl:max-h-1/2 max-xl:w-auto max-xl:p-3`}
    >
      {layer ? (
        <ColorStylePicker
          busy={busy}
          styles={lastStyleFirst(layer.id, layer.styles)}
          onStyle={(styleId) => void apply(styleId)}
          onNewStyle={() => {
            createStyle.reset();
            setDialog("style");
          }}
        />
      ) : (
        <ColorStylePicker
          busy={busy || layers.isPending}
          layers={own}
          onLayer={setActiveColorLayer}
          onNewLayer={() => setDialog("layer")}
        />
      )}
    </span>
  );

  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: Escape of the popup inside
    <span ref={trigger} onKeyDown={onEscape} className="relative">
      <Button
        variant="secondary"
        size="sm"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
      >
        {t("bible.colorTags.tag")}
      </Button>
      {open &&
        (floating
          ? createPortal(
              // the text it tags is light, and presses here keep the selection
              // biome-ignore lint/a11y/noStaticElementInteractions: Escape of the popup inside
              <div data-note-selection="" data-theme="light" onKeyDown={onEscape}>
                {popup}
              </div>,
              document.body,
            )
          : popup)}
      {dialog &&
        createPortal(
          // presses in the dialog keep the selection
          <div data-note-selection="">
            {dialog === "layer" ? (
              <ColorLayerDialog
                onClose={() => setDialog(undefined)}
                onSaved={(saved) => {
                  setDialog(undefined);
                  setActiveColorLayer(saved.id);
                }}
              />
            ) : (
              layer && (
                <Dialog
                  open
                  size="lg"
                  title={t("bible.colorTags.newStyleTitle")}
                  onClose={() => setDialog(undefined)}
                >
                  <ColorStyleForm
                    heading={false}
                    styles={layer.styles}
                    saving={createStyle.isPending}
                    error={
                      createStyle.isError
                        ? colorErrorMessage(createStyle.error, t("colorLayers.saveFailed"))
                        : ""
                    }
                    onSave={({ name, marks }) =>
                      createStyle.mutate({ id: layer.id, body: { ...marks, name } })
                    }
                    onCancel={() => setDialog(undefined)}
                  />
                </Dialog>
              )
            )}
          </div>,
          document.body,
        )}
    </span>
  );
}
