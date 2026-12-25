/** An editor asked for in the book view, which the running text opens (roadmap 0040). Kept in memory only. */
export interface EditorRequest {
  bookId: number;
  chapter: number;
  verse: number;
  /** mapping editor, revision panel, "KI neu" of the chapter */
  kind: "map" | "revise" | "ai";
}

let pending: EditorRequest | undefined;

export function requestEditor(request: EditorRequest): void {
  pending = request;
}

export const pendingEditor = (bookId: number, chapter: number): EditorRequest | undefined =>
  pending?.bookId === bookId && pending.chapter === chapter ? pending : undefined;

export function clearEditorRequest(): void {
  pending = undefined;
}
