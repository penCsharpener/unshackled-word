import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ApiError, api } from "@/lib/api";
import { bookNoteKeys, bookNotesApi } from "@/lib/bookNotes/api";
import { saveBlob } from "@/lib/download";
import { libraryKeys } from "@/lib/library/api";
import { type MyBooksImportResult, myBooksFileApi } from "@/lib/library/myBooksFile";
import { goalKeys, readingKeys, readingsApi } from "@/lib/readings/api";
import { BooksTransferPage } from "./BooksTransferPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("@/lib/download", () => ({ saveBlob: vi.fn() }));

const result = (values: Partial<MyBooksImportResult> = {}): MyBooksImportResult => ({
  preview: true,
  addedBooks: 1,
  addedAuthors: 1,
  addedPublishers: 0,
  titles: ["Bibelkunde"],
  addedReadings: 2,
  addedEntries: 7,
  skippedEntries: 0,
  addedGoals: 1,
  addedNotes: 5,
  dropped: [],
  incompleteGoals: [],
  ...values,
});
const nothing = {
  addedBooks: 0,
  titles: [],
  addedReadings: 0,
  addedEntries: 0,
  addedGoals: 0,
  addedNotes: 0,
};
const refused = (status: number, code: string) =>
  new ApiError(status, "refused", JSON.stringify({ code }));
const json = () => new File(["{}"], "my-books-1.json", { type: "application/json" });

const realImport = myBooksFileApi.import;
const server = () => ({
  export: vi
    .spyOn(myBooksFileApi, "export")
    .mockResolvedValue({ blob: new Blob(["{}"]), fileName: "my-books-20270107-180000.json" }),
  import: vi
    .spyOn(myBooksFileApi, "import")
    .mockImplementation(async (_, preview) => result({ preview })),
  readings: vi.spyOn(readingsApi, "list").mockResolvedValue([]),
  noted: vi.spyOn(bookNotesApi, "books").mockResolvedValue([]),
});
let file: ReturnType<typeof server>;

beforeEach(async () => {
  await i18n.changeLanguage("de");
  auth.status = "authenticated";
  vi.mocked(saveBlob).mockClear();
  file = server();
  file.noted.mockResolvedValue([{ id: 1 } as never]);
});
afterEach(() => vi.restoreAllMocks());

function show() {
  const router = createMemoryRouter(
    [
      { path: "/books/transfer", element: <BooksTransferPage /> },
      { path: "/login", element: <p>Anmeldung</p> },
    ],
    { initialEntries: ["/books/transfer"] },
  );
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return { router, client, user: userEvent.setup({ applyAccept: false }) };
}

const button = (name: string | RegExp) => screen.getByRole("button", { name });
const importButton = () => screen.queryByRole("button", { name: "Importieren" });
const download = () => screen.queryByRole("button", { name: "Datei herunterladen" });

async function choose() {
  const env = show();
  await env.user.upload(screen.getByLabelText(/^Exportdatei/), json());
  return env;
}

describe("Export and import of the own data", () => {
  it("sends a signed-out visitor to the login without asking anything", () => {
    auth.status = "anonymous";
    show();
    expect(screen.getByText("Anmeldung")).toBeInTheDocument();
    expect(file.readings).not.toHaveBeenCalled();
    expect(file.noted).not.toHaveBeenCalled();
  });

  it("tells a user without books that there is nothing to export yet", async () => {
    file.noted.mockResolvedValue([]);
    show();
    expect(await screen.findByText("Noch gibt es nichts zu exportieren.")).toBeInTheDocument();
    expect(download()).not.toBeInTheDocument();
    expect(screen.getByLabelText(/^Exportdatei/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Meine Bücher/ })).toHaveAttribute("href", "/books");
  });

  it("downloads the file and names it", async () => {
    const { user } = show();
    await waitFor(() => expect(download()).toBeEnabled());
    await user.click(button("Datei herunterladen"));
    expect(await screen.findByText(/my-books-20270107-180000.json/)).toBeInTheDocument();
    expect(saveBlob).toHaveBeenCalledWith(expect.any(Blob), "my-books-20270107-180000.json");
  });

  it.each([
    ["tooManyBooks", /mehr als 1.000 Bücher/],
    ["tooManyReadings", /mehr als 2.000 Lesestände/],
    ["tooManyEntries", /mehr als 50.000 Einträge/],
    ["tooManyGoals", /mehr als 200 Studienziele/],
    ["tooManyNotes", /mehr als 10.000 Notizen/],
    ["fileTooLarge", /Datei über 20 MB/],
  ])("says why the export is refused (%s)", async (code, text) => {
    file.export.mockRejectedValue(refused(409, code));
    const { user } = show();
    await waitFor(() => expect(download()).toBeEnabled());
    await user.click(button("Datei herunterladen"));
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it("previews first: counts, new books, the notice and the button", async () => {
    await choose();
    expect(await screen.findByRole("heading", { name: "Das kommt dazu" })).toBeInTheDocument();
    expect(file.import).toHaveBeenCalledExactlyOnceWith(expect.any(File), true);
    expect(screen.getByText("Buch neu in der Bibliothek")).toBeInTheDocument();
    expect(screen.getByText("Lesestände")).toBeInTheDocument();
    expect(screen.getByText("Studienziel")).toBeInTheDocument();
    expect(screen.getByText("Notizen")).toBeInTheDocument();
    expect(screen.getByText("Bibelkunde")).toBeInTheDocument();
    expect(screen.getByText(/1 Buch fehlt hier noch.*ohne deinen Namen/)).toBeInTheDocument();
    expect(screen.getByText(/Bis hierher ist nichts gespeichert/)).toBeInTheDocument();
    expect(importButton()).toBeInTheDocument();
  });

  it("groups what is left out, with a sentence for every reason", async () => {
    file.import.mockResolvedValue(
      result({
        skippedEntries: 2,
        incompleteGoals: [{ position: 1, name: "Prüfung", missing: 1 }],
        dropped: [
          { part: "note", position: 2, title: "Psalmen", reason: "noteDiffers" },
          { part: "book", position: 1, reason: "bookInvalid", field: "year" },
          { part: "reading", position: 1, title: "Grundriss", reason: "readingExists" },
          { part: "reading", position: 2, title: "Briefe", reason: "secondOpenReading" },
          { part: "reading", position: 3, title: "Kaputt", reason: "bookInvalid", field: "pages" },
          { part: "goal", position: 1, title: "Alt", reason: "goalExists" },
          { part: "goal", position: 2, reason: "goalWithoutBooks" },
          { part: "note", position: 3, title: "Psalmen", reason: "noteExists" },
          { part: "note", position: 4, reason: "bookInvalid", field: "title" },
        ],
      }),
    );
    await choose();
    await screen.findByRole("heading", { name: "Das kommt dazu" });
    for (const text of [
      "Buch ohne Titel (Nr. 1 in der Datei)",
      "Das Buch lässt sich nicht übernehmen. Das Jahr ist ungültig.",
      "Das Buch dazu lässt sich nicht übernehmen. Die Seitenzahlen sind ungültig.",
      "Das Buch dazu lässt sich nicht übernehmen. Der Titel fehlt oder ist zu lang.",
      /Du führst das Buch hier schon/,
      /mehr als einen offenen Lesestand/,
      "Ein Ziel mit diesem Namen und Termin gibt es hier schon.",
      "Studienziel ohne Namen (Nr. 2 in der Datei)",
      "Keines seiner Bücher lässt sich übernehmen.",
      "Notiz zu „Psalmen“ (Nr. 2 in der Datei)",
      "Die Notiz gibt es hier schon, mit anderem Text. Der Text hier bleibt.",
      "Die Notiz gibt es hier schon.",
      "Notiz Nr. 4 in der Datei",
      /2 Einträge mit Seiten sind nicht gültig/,
      /„Prüfung“ fehlt 1 Buch/,
    ]) {
      expect(screen.getByText(text)).toBeInTheDocument();
    }
    const groups = screen.getAllByText(/^Fällt weg: /).map((label) => label.textContent);
    expect(groups.map((g) => g?.replace(/[^a-zäöü: ]/gi, "").trim())).toEqual([
      "Fällt weg: Bücher",
      "Fällt weg: Lesestände",
      "Fällt weg: Studienziele",
      "Fällt weg: Notizen",
    ]);
  });

  it.each([
    ["book", ["key"]],
    ["reading", ["format", "book", "key", "pages", "state", "closedOn"]],
    ["goal", ["format", "name", "dueDate", "state", "books", "duplicateBook"]],
    ["note", ["format", "book", "noteId", "page", "toPage", "line", "body", "tooManyNotes"]],
  ] as const)("has an own sentence for every invalid field of a %s", async (part, fields) => {
    file.import.mockResolvedValue(
      result({
        dropped: fields.map((field, index) => ({
          part,
          position: index + 1,
          title: "T",
          reason: "invalid",
          field,
        })),
      }),
    );
    await choose();
    await screen.findByRole("heading", { name: "Das kommt dazu" });
    const group = screen.getByText(/^Fällt weg: /).closest("details") as HTMLElement;
    const sentences = within(group)
      .getAllByRole("listitem")
      .map((item) => item.textContent);
    expect(new Set(sentences).size).toBe(fields.length);
    expect(group).not.toHaveTextContent(/myBooksFile|Der Eintrag ist ungültig/);
  });

  it.each([
    [[{ part: "note", position: 1, reason: "noteExists" }], /gibt es hier schon\.$/],
    [[{ part: "goal", position: 1, reason: "invalid", field: "name" }], /kommt nichts dazu/],
    [[], /steht nichts zum Importieren/],
  ] as const)("offers no import if nothing would be added (%#)", async (dropped, heading) => {
    file.import.mockResolvedValue(result({ ...nothing, dropped: [...dropped] }));
    await choose();
    expect(await screen.findByRole("heading", { name: heading })).toBeInTheDocument();
    expect(importButton()).not.toBeInTheDocument();
    expect(screen.queryByText(/nichts gespeichert|fehlt hier noch/)).not.toBeInTheDocument();
  });

  it.each([
    ["fileFormat", /keine Exportdatei/],
    ["fileVersion", /neueren Version/],
    ["fileTooLarge", /höchstens 20 MB\.$/],
    ["tooManyBooks", /mehr als 1.000 Bücher/],
    ["tooManyReadings", /mehr als 2.000 Lesestände/],
    ["tooManyEntries", /mehr als 50.000 Einträge/],
    ["tooManyGoals", /mehr als 200 Studienziele/],
    ["tooManyNotes", /mehr als 10.000 Notizen/],
    ["tooManyNewBooks", /Bitte einen Admin, zuerst die Bibliothek zu importieren/],
    ["preview", /konnte nicht geprüft werden/],
    ["timeZone", /konnte nicht geprüft werden/],
  ])("gives a message for a refused file (%s)", async (code, message) => {
    file.import.mockRejectedValue(refused(400, code));
    await choose();
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(importButton()).not.toBeInTheDocument();
  });

  it("imports once on a double click, drops all caches and leads to the books", async () => {
    let answer: (value: MyBooksImportResult) => void = () => {};
    const { user, client } = await choose();
    await screen.findByRole("heading", { name: "Das kommt dazu" });
    const keys = [
      [...libraryKeys.all, "stale"],
      [...readingKeys.all, "stale"],
      [...goalKeys.all, "stale"],
      [...bookNoteKeys.all, "stale"],
      ["picker", "stale"],
    ];
    for (const key of keys) client.setQueryData(key, 1);
    file.import.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    await user.dblClick(button("Importieren"));
    expect(file.import).toHaveBeenCalledTimes(2);
    expect(file.import).toHaveBeenLastCalledWith(expect.any(File), false);
    await act(async () => answer(result({ preview: false })));
    expect(await screen.findByText("Der Import ist fertig.")).toBeInTheDocument();
    for (const key of keys) {
      const query = client.getQueryCache().find({ queryKey: key, exact: true });
      expect(query === undefined || query.state.isInvalidated).toBe(true);
    }
    expect(screen.queryByText(/fehlt hier noch/)).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Zu meinen Büchern" })).toHaveAttribute(
      "href",
      "/books",
    );
    // the export card asks again
    expect(file.noted.mock.calls.length).toBeGreaterThan(1);
  });

  it("keeps the preview after a failed import and drops the caches all the same", async () => {
    const { user, client } = await choose();
    await screen.findByRole("heading", { name: "Das kommt dazu" });
    client.setQueryData([...readingKeys.all, "stale"], 1);
    file.import.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    await user.click(button("Importieren"));
    expect(await screen.findByText(/Der Import wurde nicht bestätigt/)).toBeInTheDocument();
    expect(client.getQueryState([...readingKeys.all, "stale"])?.isInvalidated).toBe(true);
    await user.click(button("Importieren"));
    expect(await screen.findByText("Der Import ist fertig.")).toBeInTheDocument();
  });

  it("speaks English with the right plural", async () => {
    await i18n.changeLanguage("en");
    const env = show();
    await env.user.upload(screen.getByLabelText(/^Export file/), json());
    expect(await screen.findByText(/1 book is not in the library/)).toBeInTheDocument();
  });
});

describe("myBooksFileApi", () => {
  it("always sends preview and the time zone, and UTC if the server refuses the zone", async () => {
    vi.spyOn(Intl.DateTimeFormat.prototype, "resolvedOptions").mockReturnValue({
      timeZone: "Europe/Berlin",
    } as Intl.ResolvedDateTimeFormatOptions);
    const post = vi
      .spyOn(api, "post")
      .mockRejectedValueOnce(refused(400, "timeZone"))
      .mockResolvedValue(result());
    await realImport(json(), false);
    expect(post.mock.calls.map(([path]) => path)).toEqual([
      "/my-books/import?preview=false&timeZone=Europe%2FBerlin",
      "/my-books/import?preview=false&timeZone=UTC",
    ]);
    const form = post.mock.calls[0]?.[1] as FormData | undefined;
    expect(form?.get("file")).toBeInstanceOf(File);
  });
});
