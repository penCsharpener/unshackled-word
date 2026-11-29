import { useSyncExternalStore } from "react";

/** Box of one word cell, in px relative to the syntax line (its left edge and the top of the word). */
export interface ArcRect {
  id: number;
  left: number;
  top: number;
  width: number;
}

/** Dependent → head; the arc is drawn from `from` to `to` with the arrow at `to`. */
export interface ArcEdge {
  from: number;
  to: number;
}

/**
 * One SVG path. `arc`: dependent and head on the same visual line. `out` / `in`: the two dashed half arcs of a relation
 * that runs across a line break (out of the dependent towards the line end, into the head from the line start; only
 * `in` carries the arrow).
 */
export interface ArcPath {
  from: number;
  to: number;
  kind: "arc" | "out" | "in";
  d: string;
}

export interface ArcOptions {
  /** width of the line in px, where half arcs start and end */
  width: number;
  /** height of the free space above the words in px */
  space: number;
}

/** Words whose tops differ by less than this are on the same visual line. */
const SAME_LINE_PX = 4;
/** Gap between the word top and the start of an arc. */
const GAP_PX = 2;
const MIN_LIFT_PX = 6;
const LIFT_PER_PX = 0.18;
const HALF_ARC_LIFT = 0.8;

const round = (value: number) => Math.round(value * 10) / 10;

/**
 * Arc geometry of one syntax line. Edges whose end is not in `rects` are skipped (the head sits in another verse and
 * shows as a chip). Pure, so the geometry is tested without a layout engine.
 */
export function arcPaths(
  rects: readonly ArcRect[],
  edges: readonly ArcEdge[],
  rtl: boolean,
  { width, space }: ArcOptions,
): ArcPath[] {
  const byId = new Map(rects.map((rect) => [rect.id, rect]));
  const point = (rect: ArcRect) => ({ x: rect.left + rect.width / 2, y: rect.top - GAP_PX });
  const paths: ArcPath[] = [];
  for (const edge of edges) {
    const dependent = byId.get(edge.from);
    const head = byId.get(edge.to);
    if (!dependent || !head || dependent === head) continue;
    const p = point(dependent);
    const h = point(head);
    if (Math.abs(dependent.top - head.top) < SAME_LINE_PX) {
      const lift = Math.min(space, MIN_LIFT_PX + Math.abs(h.x - p.x) * LIFT_PER_PX);
      paths.push({
        from: edge.from,
        to: edge.to,
        kind: "arc",
        d: `M${round(p.x)},${round(p.y)} C${round(p.x)},${round(p.y - lift)} ${round(h.x)},${round(h.y - lift)} ${round(h.x)},${round(h.y)}`,
      });
      continue;
    }
    // Across a line break. The head lies on a later line when its top is larger; with right-to-left text the line
    // end is on the left.
    const forward = head.top > dependent.top;
    const outEdge = forward !== rtl ? width : 0;
    const inEdge = forward !== rtl ? 0 : width;
    const lift = space * HALF_ARC_LIFT;
    paths.push({
      from: edge.from,
      to: edge.to,
      kind: "out",
      d: `M${round(p.x)},${round(p.y)} Q${round(p.x)},${round(p.y - lift)} ${round(outEdge)},${round(p.y - lift)}`,
    });
    paths.push({
      from: edge.from,
      to: edge.to,
      kind: "in",
      d: `M${round(inEdge)},${round(h.y - lift)} Q${round(h.x)},${round(h.y - lift)} ${round(h.x)},${round(h.y)}`,
    });
  }
  return paths;
}

/** "Bögen" toggle of the Satzbau panel: all arcs, or only those of the hovered word. */
export type SyntaxArcMode = "all" | "hover";

export const SYNTAX_ARC_MODES: readonly SyntaxArcMode[] = ["all", "hover"];
export const SYNTAX_ARCS_KEY = "uw.syntax.arcs";

/**
 * The arcs to draw. `all`: every arc. `hover`: only the arcs that touch the hovered word (its arc to its head and the
 * arcs of its dependents), nothing while no word is hovered. Half arcs of a relation across a line break count too.
 */
export function visibleArcs<T extends { from: number; to: number }>(
  paths: readonly T[],
  mode: SyntaxArcMode,
  activeId: number | undefined,
): readonly T[] {
  if (mode === "all") return paths;
  if (activeId === undefined) return [];
  return paths.filter((path) => path.from === activeId || path.to === activeId);
}

function readArcMode(): SyntaxArcMode {
  try {
    return localStorage.getItem(SYNTAX_ARCS_KEY) === "hover" ? "hover" : "all";
  } catch {
    return "all";
  }
}

let arcMode: SyntaxArcMode | undefined;
const arcListeners = new Set<() => void>();

/** Current choice, read from storage on first use. */
export function getSyntaxArcMode(): SyntaxArcMode {
  arcMode ??= readArcMode();
  return arcMode;
}

/** Sets and remembers the choice (per browser); only subscribers (the toggle and the verse rows) re-render. */
export function setSyntaxArcMode(next: SyntaxArcMode) {
  if (next === getSyntaxArcMode()) return;
  arcMode = next;
  try {
    localStorage.setItem(SYNTAX_ARCS_KEY, next);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
  for (const listener of arcListeners) listener();
}

/** Forgets the cached choice so the next read goes to storage again (tests). */
export function resetSyntaxArcMode() {
  arcMode = undefined;
  for (const listener of arcListeners) listener();
}

function subscribeArcMode(listener: () => void) {
  arcListeners.add(listener);
  return () => {
    arcListeners.delete(listener);
  };
}

/**
 * The arcs choice as an external store, like the hover store: a module store instead of `ChapterPage` state, so
 * flipping it never re-renders the page or rows that do not show it.
 */
export function useSyntaxArcMode() {
  return useSyncExternalStore(subscribeArcMode, getSyntaxArcMode, () => "all" as const);
}
