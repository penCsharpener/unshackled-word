import type { ReactNode } from "react";

/** Card width in px (`w-80`). */
export const WORD_TIP_WIDTH = 320;
const GAP = 8;
/** Room the card may need below its anchor before it flips above. */
const ROOM_BELOW = 240;

export interface WordTipPosition {
  x: number;
  y: number;
  /** `y` is the card's bottom edge (the card sits above its anchor). */
  above: boolean;
}

/**
 * Where the card goes for an anchor box: under it (above when the room below is short and there is more room above), its left edge on the
 * anchor's left edge but kept inside the viewport.
 */
export function wordTipPosition(
  rect: { left: number; top: number; bottom: number },
  viewport: { width: number; height: number },
): WordTipPosition {
  const above = rect.bottom + ROOM_BELOW > viewport.height && rect.top > viewport.height / 2;
  return {
    x: Math.max(GAP, Math.min(rect.left, viewport.width - WORD_TIP_WIDTH - GAP)),
    y: above ? rect.top - GAP : rect.bottom + GAP,
    above,
  };
}

/** A word named in a syntax line of the card (head, referent, subject). */
export interface WordTipSyntaxTarget {
  form: string;
  /** `he` or `grc` */
  lang: string;
  /** Muted reference after the word when it stands in another verse, e.g. "Joh 1,1". */
  where?: string;
}

/** One line "Label: word, word" of the syntax strip; no `targets` shows `empty` (e.g. "Satzkern, kein Bezugswort"). */
export interface WordTipSyntaxLine {
  label: string;
  targets: WordTipSyntaxTarget[];
  empty?: string;
}

/** Syntax lines of the card (roadmap 0033.5f); the caller translates every text. */
export interface WordTipSyntax {
  /** Long relation name, e.g. "Subjekt" */
  relation?: string;
  /** Muted hint after the relation, e.g. "Verb ergänzt" */
  elided?: string;
  head?: WordTipSyntaxLine;
  referents?: WordTipSyntaxLine;
  subject?: WordTipSyntaxLine;
  referredBy?: WordTipSyntaxLine;
  /** Plain note, e.g. "nicht in MACULA (Nestle 1904)" for a word without syntax data. */
  note?: string;
}

function SyntaxLine({ line }: { line: WordTipSyntaxLine }) {
  return (
    <p>
      <span className="text-fg-muted">{line.label}:</span>{" "}
      {line.targets.length === 0
        ? line.empty
        : line.targets.map((target, index) => (
            // biome-ignore lint/suspicious/noArrayIndexKey: a short static list that never reorders
            <span key={index}>
              {index > 0 ? ", " : ""}
              <bdi lang={target.lang} className="font-original text-lg">
                {target.form}
              </bdi>
              {target.where ? <span className="text-fg-muted"> ({target.where})</span> : null}
            </span>
          ))}
    </p>
  );
}

export interface WordTipCardProps {
  /** Id for the anchor's `aria-describedby`. */
  id: string;
  /** Not used with `syntax`: the strip sits at a fixed place. */
  position?: WordTipPosition;
  /** The original word, shown large. */
  original: string;
  /** `he`, `arc` or `grc`; Hebrew/Aramaic run right to left inside the left-aligned card. */
  lang: string;
  /** Muted line under the word, e.g. "H1961 · to be · Verb · Qal". */
  head?: ReactNode;
  /** Mapped German words, shown after `germanLabel` ("Deutsch"). */
  german?: string;
  germanLabel?: string;
  /** Lexicon note, plain text (line breaks kept), clamped to five lines. */
  note?: string;
  /**
   * Syntax lines (roadmap 0033.5f). The card then is a strip sticky footer under 1200px, right below the sticky header from there (`.word-tip-strip`), not next to
   * the word, so it never hides words and does not move the page.
   */
  syntax?: WordTipSyntax;
}

/** Hover/focus card for one original word (LTR, left-aligned, top layer). Presentational: the caller owns position and visibility. */
export function WordTipCard({
  id,
  position,
  original,
  lang,
  head,
  german,
  germanLabel = "",
  note,
  syntax,
}: WordTipCardProps) {
  const rtl = lang !== "grc";
  if (syntax) {
    return (
      <div
        id={id}
        role="tooltip"
        dir="ltr"
        className="word-tip-strip pointer-events-none fixed z-30 flex flex-wrap items-baseline gap-x-4 gap-y-1 border-border bg-surface px-3 py-2 font-sans text-sm text-fg shadow-lg"
      >
        <span
          lang={lang}
          dir={rtl ? "rtl" : "ltr"}
          className="font-original text-2xl leading-tight"
        >
          {original}
        </span>
        {syntax.note ? <p className="text-fg-muted">{syntax.note}</p> : null}
        {syntax.relation ? (
          <p>
            {syntax.relation}
            {syntax.elided ? <span className="text-fg-muted"> ({syntax.elided})</span> : null}
          </p>
        ) : null}
        {head ? <p className="text-fg-muted">{head}</p> : null}
        {syntax.head ? <SyntaxLine line={syntax.head} /> : null}
        {syntax.referents ? <SyntaxLine line={syntax.referents} /> : null}
        {syntax.subject ? <SyntaxLine line={syntax.subject} /> : null}
        {syntax.referredBy ? <SyntaxLine line={syntax.referredBy} /> : null}
      </div>
    );
  }
  const place = position ?? { x: 0, y: 0, above: false };
  return (
    <div
      id={id}
      role="tooltip"
      popover="manual"
      dir="ltr"
      ref={(element) => {
        // measured pixel position: the only value that cannot be a design token
        element?.style.setProperty("left", `${place.x}px`);
        element?.style.setProperty("top", `${place.y}px`);
        try {
          if (element && !element.matches(":popover-open")) element.showPopover();
        } catch {
          // no popover support (jsdom, old browsers): the plain fixed card is shown
        }
      }}
      className={`pointer-events-none fixed inset-auto z-50 m-0 h-fit w-80 overflow-visible rounded-lg border border-border bg-surface p-3 text-start font-sans text-sm text-fg shadow-lg ${place.above ? "-translate-y-full" : ""}`}
    >
      <p className="mb-1">
        <span lang={lang} dir={rtl ? "rtl" : "ltr"} className="font-original text-3xl leading-snug">
          {original}
        </span>
      </p>
      {head ? <p className="text-fg-muted">{head}</p> : null}
      {german ? (
        <p className="mt-2">
          <span className="font-medium">{germanLabel}:</span> {german}
        </p>
      ) : null}
      {note ? (
        <p
          data-testid="word-tip-note"
          className="mt-2 line-clamp-5 whitespace-pre-line border-t border-border pt-2 text-fg-muted"
        >
          {note}
        </p>
      ) : null}
    </div>
  );
}
