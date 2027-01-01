import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { ApiError } from "@/lib/api";
import { saveBlob } from "@/lib/download";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import { type LibraryImportResult, libraryFileApi } from "@/lib/library/file";
import { EditLibraryPage } from "./EditLibraryPage";

const auth = vi.hoisted(() => ({
  status: "authenticated",
  user: { userId: 1, roles: ["Admin"] },
}));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("@/lib/download", () => ({ saveBlob: vi.fn() }));

const result = (values: Partial<LibraryImportResult> = {}): LibraryImportResult => ({
  preview: true,
  addedBooks: 4,
  addedAuthors: 3,
  addedPublishers: 1,
  titles: ["Auslegung", "Bibelkunde", "Propheten", "Briefe"],
  dropped: [
    { position: 1, title: "Grundriss", reason: "isbnExists", bookId: 7 },
    { position: 2, title: "Psalmenkunde", reason: "sameBook", bookId: 8 },
    { position: 3, title: "Bibelkunde", reason: "twiceInFile" },
    { position: 4, reason: "invalid", field: "year" },
  ],
  ...values,
});
const refused = (status: number, code: string) =>
  new ApiError(status, "refused", JSON.stringify({ code }));
const json = (name = "library-1.json") => new File(["{}"], name, { type: "application/json" });

const api = () => ({
  export: vi
    .spyOn(libraryFileApi, "export")
    .mockResolvedValue({ blob: new Blob(["{}"]), fileName: "library-20270107-180000.json" }),
  import: vi
    .spyOn(libraryFileApi, "import")
    .mockImplementation(async (_, preview) => result({ preview })),
});
let file: ReturnType<typeof api>;

beforeEach(async () => {
  await i18n.changeLanguage("de");
  auth.user = { userId: 1, roles: ["Admin"] };
  vi.spyOn(libraryApi, "allAuthors").mockResolvedValue({
    authors: [],
    total: 0,
    page: 1,
    pageSize: 50,
  });
  file = api();
});
afterEach(() => vi.restoreAllMocks());

function show(url = "/edit/library?tab=transfer") {
  const router = createMemoryRouter([{ path: "/edit/library", element: <EditLibraryPage /> }], {
    initialEntries: [url],
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { router, client, user: userEvent.setup({ applyAccept: false }) };
}

const input = () => screen.getByLabelText(/^Bibliotheksdatei/);
const button = (name: string | RegExp) => screen.getByRole("button", { name });
const importButton = () => screen.queryByRole("button", { name: /importieren$/ });

async function choose(chosen = json()) {
  const env = show();
  await env.user.upload(input(), chosen);
  return env;
}

describe("Transfer of the library", () => {
  it("writes large numbers as the language does", async () => {
    file.import.mockResolvedValue(result({ preview: true, addedBooks: 5000, dropped: [] }));
    await choose();
    expect(
      await screen.findByRole("heading", { name: "5.000 Bücher kommen dazu" }),
    ).toBeInTheDocument();
    expect(button("5.000 Bücher importieren")).toBeInTheDocument();
  });

  it("shows the tab to admins", async () => {
    const { user, router } = show("/edit/library");
    await user.click(screen.getByRole("tab", { name: "Übertragen" }));
    expect(router.state.location.search).toBe("?tab=transfer");
    expect(screen.getByText("„Übertragen“ sehen nur Admins.")).toBeInTheDocument();
    expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
  });

  it("gives a maintainer the page without the tab, also at its address", async () => {
    auth.user = { userId: 1, roles: ["Maintainer"] };
    show();
    expect(screen.queryByRole("tab", { name: "Übertragen" })).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Autoren" })).toHaveAttribute("aria-selected", "true");
    expect(screen.queryByText("Bibliothek herunterladen")).not.toBeInTheDocument();
    await screen.findByText("Noch keine Einträge.");
  });

  it("downloads the file and names it", async () => {
    const { user } = show();
    await user.click(button("Bibliothek herunterladen"));
    expect(
      await screen.findByText("Heruntergeladen: library-20270107-180000.json"),
    ).toBeInTheDocument();
    expect(saveBlob).toHaveBeenCalledWith(expect.any(Blob), "library-20270107-180000.json");
  });

  it("says that the download failed", async () => {
    file.export.mockRejectedValue(new TypeError("offline"));
    const { user } = show();
    await user.click(button("Bibliothek herunterladen"));
    expect(
      await screen.findByText("Die Datei konnte nicht heruntergeladen werden."),
    ).toBeInTheDocument();
  });

  it.each([
    ["fileTooLarge", /Datei über 25 MB.*Sicherung der Datenbank/],
    ["tooManyBooks", /mehr als 20.000 Bücher.*Sicherung der Datenbank/],
  ])("tells the admin what to do when the library cannot be exported (%s)", async (code, text) => {
    file.export.mockRejectedValue(refused(409, code));
    const { user } = show();
    await user.click(button("Bibliothek herunterladen"));
    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(saveBlob).not.toHaveBeenCalled();
  });

  it("previews first, with a sentence per dropped book and a link where the book is here", async () => {
    const chosen = json();
    await choose(chosen);
    const heading = await screen.findByRole("heading", {
      name: "4 Bücher kommen dazu, 4 fallen weg",
    });
    expect(heading).toHaveFocus();
    expect(file.import.mock.calls).toEqual([[chosen, true]]);
    expect(screen.getByText("Die ISBN gibt es hier schon.")).toBeVisible();
    expect(
      screen.getByText(
        "Ohne ISBN. Titel, Autoren und Seitenzahl sind gleich wie bei einem Buch hier.",
      ),
    ).toBeVisible();
    expect(screen.getByText("Steht zweimal in der Datei.")).toBeVisible();
    expect(screen.getByText("Das Jahr ist ungültig.")).toBeVisible();
    expect(screen.getByText("Buch ohne Titel (Nr. 4 in der Datei)")).toBeVisible();
    expect(
      screen.getAllByRole("link", { name: "Zum Buch" }).map((a) => a.getAttribute("href")),
    ).toEqual(["/books/7", "/books/8"]);
    expect(screen.getByText("library-1.json")).toBeInTheDocument();
    expect(button("4 Bücher importieren")).toBeEnabled();
    expect(screen.getByText(/Bis hierher ist nichts gespeichert/)).toBeInTheDocument();
  });

  it.each([
    "format",
    "title",
    "subtitle",
    "authors",
    "duplicateAuthor",
    "lastName",
    "firstName",
    "note",
    "name",
    "place",
    "pages",
    "year",
    "edition",
    "description",
    "tooManyIsbns",
    "isbnFormat",
    "isbnCheckDigit",
    "somethingNew",
  ])("says in a sentence what is wrong with %s", async (field) => {
    file.import.mockResolvedValue(
      result({
        addedBooks: 0,
        titles: [],
        dropped: [{ position: 1, title: "Buch", reason: "invalid", field }],
      }),
    );
    await choose();
    const key = field === "somethingNew" ? "other" : field;
    for (const lng of ["de", "en"]) {
      expect(i18n.exists(`libraryFile.invalid.${key}`, { lng })).toBe(true);
    }
    expect(await screen.findByText(i18n.t(`libraryFile.invalid.${key}`))).toBeInTheDocument();
    expect(screen.getByText("Aus dieser Datei kommt kein Buch dazu.")).toBeInTheDocument();
    expect(importButton()).not.toBeInTheDocument();
  });

  it.each([
    [
      [{ position: 1, title: "A", reason: "isbnExists", bookId: 7 }],
      "Alle Bücher aus dieser Datei gibt es hier schon.",
    ],
    [[], "In dieser Datei steht kein Buch."],
  ])("has no import button when there is nothing to add (%#)", async (dropped, sentence) => {
    file.import.mockResolvedValue(result({ addedBooks: 0, titles: [], dropped }));
    await choose();
    expect(await screen.findByRole("heading", { name: sentence })).toBeInTheDocument();
    expect(importButton()).not.toBeInTheDocument();
    expect(screen.queryByText(/nichts gespeichert/)).not.toBeInTheDocument();
  });

  it("uses the singular", async () => {
    file.import.mockResolvedValue(
      result({
        addedBooks: 1,
        titles: ["Eins"],
        dropped: [{ position: 1, title: "A", reason: "twiceInFile" }],
      }),
    );
    await choose();
    expect(
      await screen.findByRole("heading", { name: "1 Buch kommt dazu, 1 fällt weg" }),
    ).toBeInTheDocument();
    expect(button("1 Buch importieren")).toBeInTheDocument();
  });

  it.each([
    [refused(400, "fileFormat"), /keine Bibliotheksdatei/],
    [refused(400, "fileTooLarge"), /zu groß. Erlaubt sind höchstens 25 MB/],
    [refused(400, "fileVersion"), /neueren Version/],
    [refused(400, "tooManyBooks"), /mehr als 20.000 Bücher/],
    [new ApiError(413, "too large", "<html>413</html>"), /konnte nicht geprüft werden/],
    [new TypeError("Failed to fetch"), /konnte nicht geprüft werden/],
  ])("gives a message for a refused file (%#)", async (error, message) => {
    file.import.mockRejectedValue(error);
    await choose(new File(["x"], "foto.png", { type: "image/png" }));
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(importButton()).not.toBeInTheDocument();
  });

  it("does not send a file over 25 MB", async () => {
    const big = json();
    Object.defineProperty(big, "size", { value: 25 * 1024 * 1024 + 1 });
    await choose(big);
    expect(screen.getByText(/Die Datei ist zu groß/)).toBeInTheDocument();
    expect(file.import).not.toHaveBeenCalled();
  });

  it("drops the old preview when another file is chosen, also a late answer", async () => {
    let late: (value: LibraryImportResult) => void = () => {};
    file.import.mockImplementationOnce(() => new Promise((resolve) => (late = resolve)));
    const { user } = await choose();
    expect(screen.getByText("Die Datei wird geprüft …")).toBeInTheDocument();
    file.import.mockResolvedValueOnce(result({ addedBooks: 2, dropped: [] }));
    await user.upload(input(), json("library-2.json"));
    await screen.findByRole("heading", { name: "2 Bücher kommen dazu" });
    await act(async () => late(result()));
    expect(screen.getByRole("heading", { name: "2 Bücher kommen dazu" })).toBeInTheDocument();

    file.import.mockRejectedValueOnce(refused(400, "fileFormat"));
    await user.upload(input(), json("other.json"));
    await screen.findByText(/keine Bibliotheksdatei/);
    expect(screen.queryByRole("heading", { name: /kommen dazu/ })).not.toBeInTheDocument();

    await user.click(button("Datei entfernen"));
    expect(screen.queryByText(/keine Bibliotheksdatei/)).not.toBeInTheDocument();
  });

  it("imports once on a double click, shows the answer of the import and drops the caches", async () => {
    const chosen = json();
    const { user, client, router } = await choose(chosen);
    client.setQueryData([...libraryKeys.all, "stale"], 1);
    let answer: (value: LibraryImportResult) => void = () => {};
    file.import.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    const start = await screen.findByRole("button", { name: "4 Bücher importieren" });
    await user.dblClick(start);
    await waitFor(() => expect(start).toBeDisabled());
    expect(input()).toBeDisabled();
    expect(file.import.mock.calls).toEqual([
      [chosen, true],
      [chosen, false],
    ]);
    await act(async () => answer(result({ preview: false, addedBooks: 3, dropped: [] })));
    expect(await screen.findByText("Der Import ist fertig.")).toHaveFocus();
    const counts = within(screen.getByRole("tabpanel")).getAllByRole("listitem");
    expect(counts[0]).toHaveTextContent("3 Bücher");
    expect(importButton()).not.toBeInTheDocument();
    expect(client.getQueryData([...libraryKeys.all, "stale"])).toBeUndefined();
    await user.click(screen.getByRole("link", { name: "Fertig" }));
    expect(router.state.location.search).toBe("");
  });

  it("keeps the preview after a failed import, so it can be tried again", async () => {
    const { user } = await choose();
    const start = await screen.findByRole("button", { name: "4 Bücher importieren" });
    file.import.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    await user.click(start);
    expect(await screen.findByText(/Der Import wurde nicht bestätigt/)).toBeInTheDocument();
    await user.click(start);
    expect(await screen.findByText("Der Import ist fertig.")).toBeInTheDocument();
    expect(within(screen.getByRole("tabpanel")).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows 50 entries and 50 more on request", async () => {
    const titles = Array.from({ length: 120 }, (_, index) => `Titel ${index + 1}`);
    file.import.mockResolvedValue(result({ addedBooks: 120, titles, dropped: [] }));
    const { user } = await choose();
    await user.click(await screen.findByText("Neue Bücher (120)"));
    expect(screen.getByText("Titel 50")).toBeInTheDocument();
    expect(screen.queryByText("Titel 51")).not.toBeInTheDocument();
    await user.click(button("Weitere anzeigen"));
    expect(screen.getByText("Titel 100")).toBeInTheDocument();
    expect(screen.queryByText("Titel 101")).not.toBeInTheDocument();
    await user.click(button("Weitere anzeigen"));
    expect(screen.getByText("Titel 120")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Weitere anzeigen" })).not.toBeInTheDocument();
  });
});
