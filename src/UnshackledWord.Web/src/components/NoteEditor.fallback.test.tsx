import { render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { NoteEditor } from "./NoteEditor";
import { NoteView } from "./NoteView";

// The real MDXEditor on what it does not know, e.g. from an imported file.
const TABLE = "| Vers | Wort |\n| --- | --- |\n| 28 | Gnade |";
const IMAGE = "Ein Bild ![Karte](https://example.org/a.png)";

const view = (markdown: string) =>
  render(
    <MemoryRouter>
      <NoteView markdown={markdown} plainFallback />
    </MemoryRouter>,
  );

describe("Markdown the editor does not know", () => {
  it("shows the text of a table", async () => {
    const { container } = view(TABLE);
    await waitFor(() => expect(container.textContent).toContain("| 28 | Gnade |"));
  }, 20_000);

  it("shows a picture as plain text, never as an empty card", async () => {
    const { container } = view(IMAGE);
    await waitFor(() => expect(container.querySelector("p.note-md-content")).not.toBeNull());
    expect(container.querySelector("p.note-md-content")?.textContent).toBe(IMAGE);
  }, 20_000);

  it("opens a picture in the source view and saves it unchanged", async () => {
    const onSave = vi.fn();
    const { container } = render(
      <NoteEditor
        label="Notiz"
        initialMarkdown={IMAGE}
        showVisibility={false}
        sourceFallback
        onSave={onSave}
        onCancel={() => {}}
      />,
    );
    await waitFor(() =>
      expect(container.querySelector(".cm-content")?.textContent).toContain("![Karte]"),
    );
    expect(screen.getByRole("status")).toHaveTextContent(i18n.t("notes.sourceOnly"));
    window.dispatchEvent(new KeyboardEvent("keydown", { key: "s", ctrlKey: true }));
    expect(onSave).toHaveBeenCalledWith(IMAGE, "private");
  }, 20_000);
});
