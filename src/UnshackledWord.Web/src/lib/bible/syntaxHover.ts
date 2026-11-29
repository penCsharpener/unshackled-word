import { type RefObject, useEffect, useSyncExternalStore } from "react";
import type { GetChapterOriginalsResponse, GetSyntaxChapterResponse } from "./types";

/**
 * Role of a word while another one is hovered (or flashing): the word itself, its head, a word that depends on it, a
 * referent / implied subject (in either direction), or the target of a chip click.
 */
export type SyntaxRole = "self" | "head" | "dep" | "ref" | "flash";

/** Strongest role first; a word that takes several roles shows the strongest. */
const ROLE_ORDER: readonly SyntaxRole[] = ["flash", "self", "head", "ref", "dep"];

/** How long a chip target flashes (ms). */
export const SYNTAX_FLASH_MS = 1600;

export interface SyntaxIndex {
  /** STEP word id → verse of the chapter (only words with syntax data) */
  verseOf: ReadonlyMap<number, number>;
  /** STEP word id → original text, for every STEP word of the chapter */
  formOf: ReadonlyMap<number, string>;
  /** STEP word id → ids of the words that depend on it (their head) */
  dependentsOf: ReadonlyMap<number, readonly number[]>;
  /** STEP word id → ids of the words that name it as referent or implied subject */
  referredByOf: ReadonlyMap<number, readonly number[]>;
  /** STEP word id → Elberfelder word ids it is mapped to */
  elbIdsOf: ReadonlyMap<number, readonly number[]>;
  /** The roles of every word involved when `id` is hovered, `id` itself included. */
  rolesOf: (id: number) => ReadonlyMap<number, SyntaxRole>;
}

const EMPTY_ROLES: ReadonlyMap<number, SyntaxRole> = new Map();
const EMPTY_IDS: readonly number[] = [];

function push(map: Map<number, number[]>, key: number, value: number) {
  const list = map.get(key);
  if (list) list.push(value);
  else map.set(key, [value]);
}

/**
 * The lookups of one chapter, built once per response: dependents, reverse referents and the Elberfelder words each STEP
 * word is mapped to (`originals` links). Everything the hover needs is a map access.
 */
export function buildSyntaxIndex(
  syntax: GetSyntaxChapterResponse | undefined,
  originals: GetChapterOriginalsResponse | undefined,
): SyntaxIndex {
  const verseOf = new Map<number, number>();
  const formOf = new Map<number, string>();
  const dependentsOf = new Map<number, number[]>();
  const referredByOf = new Map<number, number[]>();
  const elbIdsOf = new Map<number, number[]>();
  const heads = new Map<number, number>();
  const references = new Map<number, number[]>();

  for (const verse of originals?.verses ?? []) {
    for (const word of verse.words) formOf.set(word.id, word.original);
    for (const link of verse.links) push(elbIdsOf, link.originalId, link.germanId);
  }
  for (const verse of syntax?.verses ?? []) {
    for (const word of verse.words) {
      const id = word.stepWordId;
      verseOf.set(id, verse.verse);
      if (word.head?.stepWordId !== undefined) {
        heads.set(id, word.head.stepWordId);
        push(dependentsOf, word.head.stepWordId, id);
      }
      for (const target of [...(word.referents ?? []), ...(word.subjectRefs ?? [])]) {
        if (target.stepWordId === undefined) continue;
        push(references, id, target.stepWordId);
        push(referredByOf, target.stepWordId, id);
      }
    }
  }

  const rolesOf = (id: number): ReadonlyMap<number, SyntaxRole> => {
    if (!verseOf.has(id)) return EMPTY_ROLES;
    const roles = new Map<number, SyntaxRole>();
    const set = (target: number | undefined, role: SyntaxRole) => {
      if (target !== undefined && !roles.has(target)) roles.set(target, role);
    };
    set(id, "self");
    set(heads.get(id), "head");
    for (const target of references.get(id) ?? EMPTY_IDS) set(target, "ref");
    for (const source of referredByOf.get(id) ?? EMPTY_IDS) set(source, "ref");
    for (const dependent of dependentsOf.get(id) ?? EMPTY_IDS) set(dependent, "dep");
    return roles;
  };

  return { verseOf, formOf, dependentsOf, referredByOf, elbIdsOf, rolesOf };
}

export interface SyntaxHoverStore {
  /** A new chapter's index; clears hover and flash. */
  setIndex: (index: SyntaxIndex) => void;
  index: () => SyntaxIndex;
  /** The hovered or focused word (`undefined` = none). */
  hover: (stepWordId: number | undefined) => void;
  hovered: () => number | undefined;
  /** Marks one word for `SYNTAX_FLASH_MS` (target of a chip click). */
  flash: (stepWordId: number) => void;
  subscribe: (listener: () => void) => () => void;
  /** The roles inside one verse: the same map instance until they change, a shared empty map for an uninvolved verse. */
  marksFor: (verse: number) => ReadonlyMap<number, SyntaxRole>;
  /** All roles, for the German text. */
  roles: () => ReadonlyMap<number, SyntaxRole>;
}

const EMPTY_INDEX = buildSyntaxIndex(undefined, undefined);

/**
 * External hover store of the syntax panel (roadmap 0033.5f). Hover state is shared by all verse rows (αὐτοῦ in John 1:3
 * lights up λόγος in 1:1) and the German text, but must not live in `ChapterPage`: rows subscribe with
 * `useSyntaxMarks` and re-render only when their own marks change.
 */
export function createSyntaxHoverStore(initial: SyntaxIndex = EMPTY_INDEX): SyntaxHoverStore {
  let index = initial;
  let hoveredId: number | undefined;
  let flashId: number | undefined;
  let flashTimer: ReturnType<typeof setTimeout> | undefined;
  let roles: ReadonlyMap<number, SyntaxRole> = EMPTY_ROLES;
  let byVerse: ReadonlyMap<number, ReadonlyMap<number, SyntaxRole>> = new Map();
  const listeners = new Set<() => void>();

  function recompute() {
    const next = new Map(hoveredId === undefined ? EMPTY_ROLES : index.rolesOf(hoveredId));
    if (flashId !== undefined) next.set(flashId, "flash");
    // keep the instance of every verse whose marks did not change
    const grouped = new Map<number, Map<number, SyntaxRole>>();
    for (const [id, role] of next) {
      const verse = index.verseOf.get(id);
      if (verse === undefined) continue;
      const marks = grouped.get(verse) ?? new Map<number, SyntaxRole>();
      marks.set(id, role);
      grouped.set(verse, marks);
    }
    const merged = new Map<number, ReadonlyMap<number, SyntaxRole>>();
    for (const [verse, marks] of grouped) {
      const before = byVerse.get(verse);
      merged.set(verse, before && sameMarks(before, marks) ? before : marks);
    }
    roles = next;
    byVerse = merged;
    for (const listener of listeners) listener();
  }

  function clearFlash() {
    clearTimeout(flashTimer);
    flashTimer = undefined;
    flashId = undefined;
  }

  return {
    setIndex(next) {
      if (next === index) return;
      index = next;
      hoveredId = undefined;
      clearFlash();
      recompute();
    },
    index: () => index,
    hover(id) {
      if (id === hoveredId) return;
      hoveredId = id;
      recompute();
    },
    hovered: () => hoveredId,
    flash(id) {
      clearFlash();
      flashId = id;
      flashTimer = setTimeout(() => {
        flashId = undefined;
        flashTimer = undefined;
        recompute();
      }, SYNTAX_FLASH_MS);
      recompute();
    },
    subscribe(listener) {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
    marksFor: (verse) => byVerse.get(verse) ?? EMPTY_ROLES,
    roles: () => roles,
  };
}

function sameMarks(a: ReadonlyMap<number, SyntaxRole>, b: ReadonlyMap<number, SyntaxRole>) {
  if (a.size !== b.size) return false;
  for (const [id, role] of a) if (b.get(id) !== role) return false;
  return true;
}

/** The marks of one verse; stable between renders, so a hover elsewhere does not re-render the caller. */
export function useSyntaxMarks(store: SyntaxHoverStore, verse: number) {
  return useSyncExternalStore(
    store.subscribe,
    () => store.marksFor(verse),
    () => EMPTY_ROLES,
  );
}

const HIGHLIGHT_NAMES = ROLE_ORDER.map((role) => `syntax-${role}`);

/**
 * Marks the German words mapped to the hovered words through the CSS Custom Highlight API (`::highlight(syntax-head)` etc.
 * in `index.css`). The German verse text is rendered by `ChapterPage`, so React state for it would re-render the page;
 * highlights need no render at all. The words are found by their static `data-elb-word-id`. Without the API the panel
 * still works, just without German marks.
 */
export function useSyntaxGermanHighlight(
  store: SyntaxHoverStore,
  containerRef: RefObject<HTMLElement | null>,
  enabled: boolean,
) {
  useEffect(() => {
    const registry = typeof CSS !== "undefined" ? CSS.highlights : undefined;
    if (!enabled || !registry || typeof Highlight === "undefined") return;
    const clear = () => {
      for (const name of HIGHLIGHT_NAMES) registry.delete(name);
    };
    const apply = () => {
      clear();
      const container = containerRef.current;
      if (!container) return;
      const ranges = new Map<SyntaxRole, Range[]>();
      for (const [stepId, role] of store.roles()) {
        for (const elbId of store.index().elbIdsOf.get(stepId) ?? EMPTY_IDS) {
          const element = container.querySelector(`[data-elb-word-id="${elbId}"]`);
          if (!element) continue;
          const range = document.createRange();
          range.selectNodeContents(element);
          ranges.set(role, [...(ranges.get(role) ?? []), range]);
        }
      }
      ROLE_ORDER.forEach((role, position) => {
        const list = ranges.get(role);
        if (!list) return;
        const highlight = new Highlight(...list);
        // a word with several roles shows the strongest one
        highlight.priority = ROLE_ORDER.length - position;
        registry.set(`syntax-${role}`, highlight);
      });
    };
    apply();
    const unsubscribe = store.subscribe(apply);
    return () => {
      unsubscribe();
      clear();
    };
  }, [store, containerRef, enabled]);
}
