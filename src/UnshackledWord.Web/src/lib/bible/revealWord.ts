/** Room kept between the word and the edge it was hidden behind (px). */
const GAP = 8;

/** Lower edge of what the reader can see: the study sheet covers the bottom on small screens. */
export function visibleBottom(): number {
  const sheet = document.querySelector<HTMLElement>("[data-study-sheet]");
  return window.innerHeight - (sheet?.offsetHeight ?? 0);
}

/** The shown word with this `wordKey`. */
export function wordElement(key: string): HTMLElement | null {
  return document.querySelector<HTMLElement>(`[data-word-key="${key}"]`);
}

/** Scrolls the window just far enough that the word is neither behind the sticky head nor behind the study sheet. */
export function revealWord(element: HTMLElement): void {
  const row = element.closest(".verse-row");
  // `.verse-row` keeps the height of everything sticky (plus a small gap) as its scroll margin
  const top = row ? Number.parseFloat(getComputedStyle(row).scrollMarginTop) || 0 : 0;
  const rect = element.getBoundingClientRect();
  const below = rect.bottom - visibleBottom();
  if (rect.top < top - GAP) window.scrollBy(0, rect.top - top);
  else if (below > 0) window.scrollBy(0, Math.min(below + GAP, rect.top - top));
}
