import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import type { BookNote } from "@/lib/bookNotes/api";
import { bookNotesApi } from "@/lib/bookNotes/api";
import { noteReference } from "@/lib/bookNotes/reference";
import { saveBlob } from "@/lib/download";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import { fakeBookNotes, note } from "@/test/fakeBookNotes";
import { BOOK, fakeReadings, refusal, type Start } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";

vi.mock("@/lib/download", () => ({ saveBlob: vi.fn() }));
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));
vi.mock("@/lib/bookNotes/reference", async (original) => {
  const actual = await original<typeof import("@/lib/bookNotes/reference")>();
  return { noteReference: vi.fn(actual.noteReference) };
});
const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

function show(notes: BookNote[] = [], ...readings: Start[]) {
  fakeReadings(BOOK, ...readings);
  const server = fakeBookNotes(...notes);
  const router = createMemoryRouter(
    [
      { path: "/books", element: <p>Bücherliste</p> },
      { path: "/books/:id", element: <LibraryBookPage /> },
    ],
    { initialEntries: ["/books/7"] },
  );
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { server, router, client, user: userEvent.setup() };
}

const card = async () => {
  const heading = await screen.findByRole("heading", { name: /^Meine Notizen/ });
  return within(heading.closest("section") as HTMLElement);
};
const dialog = (name: string) => within(screen.getByRole("dialog", { name }));
const body = () => screen.findByLabelText("Notiztext");

async function startNote() {
  const env = show();
  await env.user.click(await (await card()).findByRole("button", { name: "Notiz schreiben" }));
  await env.user.type(await body(), "Mein Text");
  return env;
}

const save = (user: ReturnType<typeof userEvent.setup>) =>
  user.click(screen.getByRole("button", { name: "Speichern" }));

describe("Notes on the book page", () => {
  it("writes a note with page and line on a book without a reading", async () => {
    const { server, user } = show();
    const notes = await card();
    expect(await notes.findByText(/Deine Notizen siehst nur du/)).toBeInTheDocument();
    await user.click(notes.getByRole("button", { name: "Notiz schreiben" }));
    const page = screen.getByLabelText("Seite");
    await waitFor(() => expect(page).toHaveFocus());
    expect(page).toHaveAttribute("inputmode", "numeric");
    expect(screen.getByLabelText("Zeile")).toHaveAttribute("inputmode", "numeric");
    await user.type(page, "34");
    await user.type(screen.getByLabelText("Zeile"), "12");
    await user.type(await body(), "- Röm 8,28");
    expect(screen.queryByLabelText("Sichtbarkeit")).not.toBeInTheDocument();
    await save(user);
    expect(server.create).toHaveBeenCalledWith(BOOK.id, {
      fromPage: 34,
      line: 12,
      bodyMarkdown: "- Röm 8,28",
    });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    // the saved note is the open one
    const row = await notes.findByRole("button", { name: /S. 34, Z. 12/ });
    expect(row).toHaveAttribute("aria-expanded", "true");
    expect(await notes.findByTestId("note-body")).toHaveTextContent("Röm 8,28");
  });

  it("keeps the order of the server, writes the references and opens one note at a time", async () => {
    const { user } = show(
      [
        note({ id: "a" }),
        note({ id: "b", fromPage: 12 }),
        note({ id: "c", fromPage: 34, toPage: 36 }),
        note({ id: "d", fromPage: 40, toPage: 41, line: 3 }),
      ],
      {},
    );
    const notes = await card();
    const rows = await notes.findAllByRole("button", { name: /Text/ });
    expect(rows.map((row) => row.textContent)).toEqual([
      expect.stringContaining("Zum ganzen Buch"),
      expect.stringContaining("S. 12"),
      expect.stringContaining("S. 34–36"),
      expect.stringContaining("S. 40, Z. 3 bis S. 41"),
    ]);
    const [first, second, third] = rows as [HTMLElement, HTMLElement, HTMLElement];
    await user.click(first);
    expect(await notes.findByTestId("note-body")).toHaveTextContent("Text a");

    // typing and opening render only what they concern
    const renders = vi.mocked(noteReference);
    renders.mockClear();
    await user.click(second);
    expect(renders.mock.calls.map(([, entry]) => entry.fromPage)).toEqual([undefined, 12]);
    await user.click(notes.getByRole("button", { name: "Bearbeiten" }));
    const text = await body();
    renders.mockClear();
    await user.type(text, " und mehr");
    await user.type(screen.getByLabelText("Zeile"), "4");
    expect(renders).not.toHaveBeenCalled();
    expect(third).toHaveAttribute("aria-expanded", "false");
  });

  it("changes a note and sends the time it was loaded with unchanged", async () => {
    const { server, user } = show([note({ id: "a", fromPage: 5, line: 2 })]);
    const notes = await card();
    await user.click(await notes.findByRole("button", { name: /S. 5/ }));
    await user.click(notes.getByRole("button", { name: "Bearbeiten" }));
    await user.clear(screen.getByLabelText("Zeile"));
    await user.type(await body(), " neu");
    await save(user);
    expect(server.update).toHaveBeenCalledWith(
      "a",
      { fromPage: 5, bodyMarkdown: "Text a neu" },
      "2027-01-01T10:00:00.000001Z",
    );
  });

  it.each([
    ["Bis Seite", "3", "Bitte eine Seite eingeben."],
    ["Zeile", "3", "Bitte eine Seite eingeben."],
    ["Seite", "0", "1 bis 10.000"],
    ["Seite", "10001", "1 bis 10.000"],
  ])("refuses %s %s before sending", async (label, value, message) => {
    const { server, user } = await startNote();
    await user.type(screen.getByLabelText(label), value);
    await save(user);
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(server.create).not.toHaveBeenCalled();
  });

  it("checks the last page and the line, and only hints at a page outside the book", async () => {
    const { server, user } = await startNote();
    await user.type(screen.getByLabelText("Seite"), "120");
    expect(screen.getByText(/die Seiten 1 bis 100\. Speichern kannst du/)).toBeInTheDocument();
    await user.type(screen.getByLabelText("Bis Seite"), "120");
    await user.type(screen.getByLabelText("Zeile"), "201");
    await save(user);
    expect(screen.getByText("Muss nach der Seite liegen.")).toBeInTheDocument();
    expect(screen.getByText("1 bis 200")).toBeInTheDocument();
    await user.clear(screen.getByLabelText("Bis Seite"));
    await user.clear(screen.getByLabelText("Zeile"));
    await save(user);
    await waitFor(() => expect(server.create).toHaveBeenCalledOnce());
  });

  it.each([
    [400, "unknownBook", /Das Buch gibt es nicht mehr/],
    [400, "page", "1 bis 10.000"],
    [400, "toPage", "Muss nach der Seite liegen."],
    [400, "line", "1 bis 200"],
    [400, "body", /Bitte etwas schreiben/],
    [400, "updatedAt", /konnte nicht gespeichert werden/],
    [409, "tooManyNotes", /schon 500 Notizen/],
    [500, "", /konnte nicht gespeichert werden/],
  ])("keeps the text after %i %s", async (status, code, message) => {
    const { server, user } = await startNote();
    server.create.mockRejectedValue(refusal(status, code));
    await save(user);
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(await body()).toHaveValue("Mein Text");
  });

  it.each([
    [409, "noteChanged", /an anderer Stelle geändert/],
    [404, "notFound", /gibt es nicht mehr/],
  ])("offers a new note after %i %s", async (status, code, message) => {
    const { server, user } = show([note({ id: "a" })]);
    const notes = await card();
    await user.click(await notes.findByRole("button", { name: /Text a/ }));
    await user.click(notes.getByRole("button", { name: "Bearbeiten" }));
    await user.type(await body(), " meins");
    server.update.mockRejectedValue(refusal(status, code));
    await save(user);
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(await body()).toHaveValue("Text a meins");
    await user.click(screen.getByRole("button", { name: "Als neue Notiz speichern" }));
    expect(server.create).toHaveBeenCalledWith(BOOK.id, { bodyMarkdown: "Text a meins" });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("asks before unsaved text is dropped by Esc, the backdrop or Abbrechen", async () => {
    const { user } = await startNote();
    for (const close of [
      () => user.keyboard("{Escape}"),
      () => user.click(screen.getByRole("dialog", { name: "Neue Notiz" })),
      () => user.click(screen.getByRole("button", { name: "Abbrechen" })),
    ]) {
      await close();
      const question = dialog("Änderungen verwerfen?");
      await user.click(question.getByRole("button", { name: "Weiterschreiben" }));
      expect(await body()).toHaveValue("Mein Text");
    }
    await user.click(screen.getByRole("button", { name: "Abbrechen" }));
    await user.click(screen.getByRole("button", { name: "Verwerfen" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("closes without a question when nothing was changed", async () => {
    const { user } = show();
    await user.click(await (await card()).findByRole("button", { name: "Notiz schreiben" }));
    await body();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("asks before the page is left with unsaved text", async () => {
    const { router, user } = await startNote();
    void router.navigate("/books");
    await user.click(await screen.findByRole("button", { name: "Weiterschreiben" }));
    expect(router.state.location.pathname).toBe("/books/7");
    expect(await body()).toHaveValue("Mein Text");
    const unload = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(unload);
    expect(unload.defaultPrevented).toBe(true);
    void router.navigate("/books");
    await user.click(await screen.findByRole("button", { name: "Verwerfen" }));
    expect(await screen.findByText("Bücherliste")).toBeInTheDocument();
  });

  it("keeps the dialog and its text when the book is gone on a reload", async () => {
    const { client, server, user } = await startNote();
    vi.spyOn(libraryApi, "book").mockResolvedValue(null);
    await act(() => client.invalidateQueries({ queryKey: libraryKeys.all }));
    expect(await body()).toHaveValue("Mein Text");
    server.create.mockRejectedValue(refusal(400, "unknownBook"));
    await save(user);
    expect(await screen.findByText(/Das Buch gibt es nicht mehr/)).toBeInTheDocument();
    expect(await body()).toHaveValue("Mein Text");
    await user.click(screen.getByRole("button", { name: "Abbrechen" }));
    await user.click(screen.getByRole("button", { name: "Verwerfen" }));
    expect(
      await screen.findByRole("heading", { name: i18n.t("library.notFound") }),
    ).toBeInTheDocument();
  });

  it("deletes a note after a question", async () => {
    const { server, user } = show([note({ id: "a", fromPage: 5 })]);
    const notes = await card();
    await user.click(await notes.findByRole("button", { name: /S. 5/ }));
    await user.click(notes.getByRole("button", { name: "Löschen" }));
    const question = dialog("Notiz löschen?");
    expect(question.getByText(/„S. 5“/)).toBeInTheDocument();
    await user.click(question.getByRole("button", { name: "Endgültig löschen" }));
    expect(server.remove).toHaveBeenCalledWith("a");
    expect(await notes.findByText(/Deine Notizen siehst nur du/)).toBeInTheDocument();
  });

  it("offers a second button in the head in one column", async () => {
    vi.stubGlobal("matchMedia", (query: string) => ({
      matches: query === "(width < 64rem)",
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
    const { user } = show([note({ id: "a" })], {});
    await (await card()).findByRole("button", { name: /Text a/ });
    const [head] = screen.getAllByRole("button", { name: "Notiz schreiben" });
    expect(screen.getAllByRole("button", { name: "Notiz schreiben" })).toHaveLength(2);
    await user.click(head as HTMLElement);
    expect(screen.getByRole("dialog", { name: "Neue Notiz" })).toBeInTheDocument();
  });

  it("says when the notes cannot be loaded", async () => {
    const { server } = show();
    server.list.mockRejectedValue(refusal(500, ""));
    expect(await (await card()).findByRole("alert")).toHaveTextContent(
      "Die Notizen konnten nicht geladen werden.",
    );
  });
});

describe("Download of the notes", () => {
  const download = () => screen.findByRole("button", { name: "Notizen herunterladen" });

  it("is offered only with a note", async () => {
    show();
    await (await card()).findByRole("button", { name: "Notiz schreiben" });
    await (await card()).findByText(/Deine Notizen siehst nur du/);
    expect(screen.queryByRole("button", { name: "Notizen herunterladen" })).not.toBeInTheDocument();
  });

  it.each(["de", "en"] as const)("saves the file of the server (%s)", async (language) => {
    await i18n.changeLanguage(language);
    const blob = new Blob(["# x"]);
    const request = vi
      .spyOn(bookNotesApi, "download")
      .mockResolvedValue({ blob, fileName: "notizen-buch.md" });
    const { user } = show([note({ id: "a" })]);
    await user.click(await screen.findByRole("button", { name: i18n.t("bookNotes.download") }));
    expect(request).toHaveBeenCalledWith(BOOK.id, language);
    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(blob, "notizen-buch.md"));
  });

  it.each([
    [refusal(400, "unknownBook"), "Das Buch gibt es nicht mehr in der Bibliothek."],
    [refusal(404, "notFound"), "Zu diesem Buch gibt es keine Notizen mehr."],
    [new TypeError("offline"), "Die Notizen konnten nicht heruntergeladen werden."],
  ])("says why there is no file (%#)", async (error, message) => {
    vi.spyOn(bookNotesApi, "download").mockRejectedValue(error);
    const { user } = show([note({ id: "a" })]);
    await user.click(await download());
    expect(await screen.findByText(message)).toBeInTheDocument();
  });

  it("calls a note without page in English what the file calls it", async () => {
    await i18n.changeLanguage("en");
    show([note({ id: "a" })]);
    expect(await screen.findByRole("button", { name: /The whole book/ })).toBeInTheDocument();
  });
});
