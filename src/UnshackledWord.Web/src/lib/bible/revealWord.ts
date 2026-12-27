/** Room kept between the word and the edge it was hidden behind (px). */
const GAP = 8;

/** Lower edge of what the reader can see: the study sheet covers the bottom on small screens. */
export function visibleBottom(): number {
  const sheet = document.querySelector<HTMLElement>("[data-study-sheet]");
  return window.innerHeight - (sheet?.offsetHeight ?? 0);
}

/** The original word on a page that was clicked last: several can belong to one German word. */
let chosen: HTMLElement | undefined;
export function chooseWordElement(element: HTMLElement | undefined): void {
  chosen = element;
}

/** The shown word with this `wordKey`; on a page with original text a word that is mapped to it. */
export function wordElement(key: string): HTMLElement | null {
  if (chosen?.isConnected && chosen.dataset.wordKey === key) return chosen;
  const found = [...document.querySelectorAll<HTMLElement>(`[data-word-key="${key}"]`)];
  // not on the hidden neighbour of the shown page or column, if it is on the shown one too
  return found.find((element) => !element.closest("[inert]")) ?? found[0] ?? null;
}

/** What bringing words into view has scrolled a book area, to give it back. */
let revealed: { area: HTMLElement; from: number; to: number; left?: number } | undefined;

/** Scrolls the book area back after the word detail has closed, unless the reader has scrolled since. */
export function undoReveal(): void {
  if (revealed && revealed.area.scrollTop === revealed.to) {
    revealed.area.scrollTop = revealed.from;
    if (revealed.left !== undefined) revealed.area.scrollLeft = revealed.left;
  }
  revealed = undefined;
}

/** Scrolls the window just far enough that the word is neither behind the sticky head nor behind the study sheet. */
export function revealWord(element: HTMLElement): void {
  // the book view does not scroll the window but its own area
  const area = element.closest<HTMLElement>(".book-area");
  if (area) {
    const box = area.getBoundingClientRect();
    const rect = element.getBoundingClientRect();
    const bottom = Math.min(box.bottom, visibleBottom());
    const from = area.scrollTop;
    if (rect.top < box.top) area.scrollTop -= box.top - rect.top + GAP;
    else if (rect.bottom > bottom) area.scrollTop += rect.bottom - bottom + GAP;
    // a zoomed page also scrolls sideways
    const left = area.scrollLeft;
    if (area.hasAttribute("data-zoom")) {
      if (rect.left < box.left) area.scrollLeft -= box.left - rect.left + GAP;
      else if (rect.right > box.right) area.scrollLeft += rect.right - box.right + GAP;
    }
    if (area.scrollTop !== from || area.scrollLeft !== left) {
      // several steps in one open detail go back to where the first one started
      const same = revealed?.area === area && revealed.to === from ? revealed : undefined;
      revealed = {
        area,
        from: same?.from ?? from,
        to: area.scrollTop,
        left: same?.left ?? (area.hasAttribute("data-zoom") ? left : undefined),
      };
    }
    return;
  }
  const row = element.closest(".verse-row");
  // `.verse-row` keeps the height of everything sticky (plus a small gap) as its scroll margin
  const top = row ? Number.parseFloat(getComputedStyle(row).scrollMarginTop) || 0 : 0;
  const rect = element.getBoundingClientRect();
  const below = rect.bottom - visibleBottom();
  if (rect.top < top - GAP) window.scrollBy(0, rect.top - top);
  else if (below > 0) window.scrollBy(0, Math.min(below + GAP, rect.top - top));
}
