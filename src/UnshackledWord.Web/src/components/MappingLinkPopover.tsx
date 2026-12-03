import { useLayoutEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { VerseMappingMorpheme } from "@/lib/bible/types";
import { Button } from "./Button";

/** One link of the selected German tile, as the popover shows it. */
export interface MappingPopoverLink {
  key: string;
  /** German word (part) and original word, for the head line and the labels. */
  german: string;
  original: string;
  unit: boolean;
  /** Changed against the loaded mapping (accent border). */
  edited: boolean;
  /** Morphemes of a Hebrew word; the part picker shows only for two or more. */
  morphemes: readonly VerseMappingMorpheme[];
  /** Strong's of the morpheme the link renders now. */
  morpheme: string;
}

export interface MappingLinkPopoverProps {
  /** The tile the card points at; measured on every render, scroll and resize. */
  anchor: () => HTMLElement | null | undefined;
  /** `he` or `grc` */
  originalLang: string;
  links: readonly MappingPopoverLink[];
  readOnly?: boolean;
  onToggleRole: (key: string) => void;
  onPickMorpheme: (key: string, strongs: string) => void;
  onDisconnect: (key: string) => void;
}

const GAP = 10;
const EDGE = 8;

/** STEP glosses like ": beginning»first:1_beginning" shown short ("beginning"); the full one stays in the title. */
export function shortGloss(gloss: string | undefined): string {
  return (
    (gloss ?? "")
      .split("»")[0]
      ?.replace(/^[\s:]+/, "")
      .trim() ?? ""
  );
}

/**
 * Card in the top layer pointing at the selected German tile of the mapping editor: per link the original word, the part
 * (morpheme) it renders as one button per part, the head/unit role and "Lösen". Above the tile when there is room, so the
 * original row stays visible; it never takes focus and closes with the selection.
 */
export function MappingLinkPopover({
  anchor,
  originalLang,
  links,
  readOnly = false,
  onToggleRole,
  onPickMorpheme,
  onDisconnect,
}: MappingLinkPopoverProps) {
  const { t } = useTranslation();
  const card = useRef<HTMLDivElement>(null);
  const arrow = useRef<HTMLSpanElement>(null);

  useLayoutEffect(() => {
    const element = card.current;
    if (!element) return;
    try {
      if (!element.matches(":popover-open")) element.showPopover();
    } catch {
      // no popover support (jsdom, old browsers): the plain fixed card is shown
    }
    function place() {
      const target = anchor();
      if (!element || !target) return;
      const rect = target.getBoundingClientRect();
      const width = element.offsetWidth;
      const height = element.offsetHeight;
      const center = rect.left + rect.width / 2;
      const left = Math.max(EDGE, Math.min(center - width / 2, window.innerWidth - width - EDGE));
      const above = rect.top - GAP - height >= EDGE;
      // measured pixel position: the only value that cannot be a design token
      element.style.setProperty("left", `${left}px`);
      element.style.setProperty("top", `${above ? rect.top - GAP - height : rect.bottom + GAP}px`);
      if (arrow.current) arrow.current.dataset.side = above ? "above" : "below";
      arrow.current?.style.setProperty(
        "left",
        `${Math.max(12, Math.min(center - left, width - 12))}px`,
      );
    }
    place();
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => {
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  });

  const first = links[0];
  if (!first) return null;

  return (
    <div
      ref={card}
      role="dialog"
      aria-label={t("bible.mapping.chip.popover", { german: first.german })}
      data-testid="mapping-link-popover"
      popover="manual"
      className="fixed inset-auto z-50 m-0 flex h-fit w-80 flex-col overflow-visible rounded-lg border border-accent bg-surface p-3 font-sans text-sm text-fg shadow-lg"
    >
      <span ref={arrow} aria-hidden="true" className="map-popover-arrow" />
      {links.map((link, index) => {
        const values = { german: link.german, original: link.original };
        return (
          <div
            key={link.key}
            data-status={link.edited ? "edited" : "unchanged"}
            className={`flex flex-col gap-2 ${index > 0 ? "mt-3 border-t border-border pt-3" : ""}`}
          >
            <p className="flex items-baseline gap-1">
              <strong>{link.german}</strong>
              <span aria-hidden="true">→</span>
              <span lang={originalLang} className="font-original text-lg">
                {link.original}
              </span>
              {link.edited && (
                <span aria-hidden="true" className="ml-auto text-xs text-accent">
                  ●
                </span>
              )}
            </p>
            {link.morphemes.length > 1 && (
              <fieldset
                aria-label={t("bible.mapping.roles.morphemeOf", values)}
                className="m-0 flex flex-col gap-1 border-0 p-0"
              >
                <legend className="mb-1 p-0 text-xs text-fg-muted">
                  {t("bible.mapping.chip.partHint", { german: link.german })}
                </legend>
                <div dir={originalLang === "he" ? "rtl" : "ltr"} className="flex gap-1.5">
                  {link.morphemes.map((m) => (
                    <Button
                      key={m.strongs}
                      variant="secondary"
                      size="sm"
                      disabled={readOnly}
                      aria-pressed={link.morpheme === m.strongs}
                      title={[m.isMain ? t("bible.mapping.roles.main") : "", m.gloss ?? ""]
                        .filter(Boolean)
                        .join(" · ")}
                      className="flex-1 flex-col gap-0"
                      onClick={() => onPickMorpheme(link.key, m.strongs)}
                    >
                      {m.original && (
                        <span lang={originalLang} className="font-original text-lg">
                          {m.original}
                        </span>
                      )}
                      <span dir="ltr" className="text-xs">
                        {[shortGloss(m.gloss), m.isMain ? "★" : ""].filter(Boolean).join(" ")}
                      </span>
                      <code dir="ltr" className="text-xs text-fg-muted">
                        {m.strongs}
                      </code>
                    </Button>
                  ))}
                </div>
              </fieldset>
            )}
            <div className="flex items-center gap-2">
              {readOnly ? (
                <span className="text-fg-muted">
                  {link.unit ? t("bible.mapping.roles.unit") : t("bible.mapping.roles.head")}
                </span>
              ) : (
                <>
                  <Button
                    variant="secondary"
                    size="sm"
                    aria-pressed={link.unit}
                    aria-label={t("bible.mapping.roles.toggle", values)}
                    title={t("bible.mapping.roles.keyHint")}
                    onClick={() => onToggleRole(link.key)}
                  >
                    {link.unit ? t("bible.mapping.roles.unit") : t("bible.mapping.roles.head")}
                  </Button>
                  <Button
                    variant="ghost"
                    size="sm"
                    className="ml-auto"
                    aria-label={t("bible.mapping.chip.disconnect", values)}
                    onClick={() => onDisconnect(link.key)}
                  >
                    {t("bible.mapping.chip.unlink")}
                  </Button>
                </>
              )}
            </div>
          </div>
        );
      })}
    </div>
  );
}
