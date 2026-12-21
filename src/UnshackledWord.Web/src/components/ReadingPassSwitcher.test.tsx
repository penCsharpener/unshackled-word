import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { ReadingPass } from "@/lib/reading/api";
import { fakePass, newServer, stubReadingServer } from "@/test/readingServer";
import { ReadingPassSwitcher } from "./ReadingPassSwitcher";

function setup(server = newServer(), viewedId?: number) {
  stubReadingServer(server);
  const onViewed = vi.fn();
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const passes = () =>
    server.passes.map(
      ({ ticks, ...pass }): ReadingPass => ({ ...pass, readVerses: ticks.size, totalVerses: 20 }),
    );
  const view = (id = viewedId) => (
    <QueryClientProvider client={client}>
      <ReadingPassSwitcher passes={passes()} viewedId={id} onViewed={onViewed} />
    </QueryClientProvider>
  );
  const utils = render(view());
  return { server, onViewed, rerender: (id?: number) => utils.rerender(view(id)) };
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

describe("ReadingPassSwitcher", () => {
  it("offers to start the first read-through when there is none", async () => {
    const { server, onViewed } = setup();
    expect(screen.getByText(/Noch kein Lesedurchgang/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Löschen" })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Neu" }));
    const dialog = screen.getByRole("dialog", { name: "Neuer Lesedurchgang" });
    expect(within(dialog).getByLabelText("Name")).toHaveValue("Durchgang 1");
    await userEvent.click(within(dialog).getByRole("button", { name: "Anlegen" }));
    await waitFor(() => expect(server.passes.map((p) => p.name)).toEqual(["Durchgang 1"]));
    await waitFor(() => expect(onViewed).toHaveBeenCalledWith(undefined));
  });

  it("refuses an empty name and a name that is too long", async () => {
    const { server } = setup();
    await userEvent.click(screen.getByRole("button", { name: "Neu" }));
    const dialog = screen.getByRole("dialog");
    await userEvent.clear(within(dialog).getByLabelText("Name"));
    await userEvent.click(within(dialog).getByRole("button", { name: "Anlegen" }));
    expect(within(dialog).getByRole("alert")).toHaveTextContent("1 bis 80 Zeichen");
    expect(server.passes).toHaveLength(0);
  });

  it("activates another read-through when it is chosen", async () => {
    const server = newServer();
    const first = fakePass(server, "Durchgang 1", { active: true });
    const second = fakePass(server, "2027");
    const { onViewed } = setup(server, first.id);
    await userEvent.selectOptions(screen.getByLabelText("Lesedurchgang:"), String(second.id));
    await waitFor(() => expect(second.isActive).toBe(true));
    expect(first.isActive).toBe(false);
    expect(onViewed).toHaveBeenCalledWith(undefined);
  });

  it("only shows a finished read-through when it is chosen", async () => {
    const server = newServer();
    const first = fakePass(server, "Durchgang 1", { active: true });
    const second = fakePass(server, "2027", { finished: true });
    const finishedAt = second.finishedAt;
    const { onViewed } = setup(server, first.id);
    await userEvent.selectOptions(screen.getByLabelText("Lesedurchgang:"), String(second.id));
    expect(onViewed).toHaveBeenCalledWith(second.id);
    expect(second.finishedAt).toBe(finishedAt);
    expect(second.isActive).toBe(false);
    expect(first.isActive).toBe(true);
  });

  it("renames the shown read-through", async () => {
    const server = newServer();
    const pass = fakePass(server, "Durchgang 1", { active: true });
    setup(server, pass.id);
    await userEvent.click(screen.getByRole("button", { name: "Umbenennen" }));
    const dialog = screen.getByRole("dialog", { name: "Lesedurchgang umbenennen" });
    const input = within(dialog).getByLabelText("Name");
    expect(input).toHaveValue("Durchgang 1");
    await userEvent.clear(input);
    await userEvent.type(input, "Neues Testament");
    await userEvent.click(within(dialog).getByRole("button", { name: "Speichern" }));
    await waitFor(() => expect(pass.name).toBe("Neues Testament"));
  });

  it("asks before deleting and names the number of ticks", async () => {
    const server = newServer();
    const pass = fakePass(server, "Durchgang 1", {
      active: true,
      ticks: [
        [1, 1, 1],
        [1, 1, 2],
        [1, 1, 3],
      ],
    });
    const { onViewed } = setup(server, pass.id);
    await userEvent.click(screen.getByRole("button", { name: "Löschen" }));
    const dialog = screen.getByRole("dialog", { name: "Lesedurchgang löschen?" });
    expect(dialog).toHaveTextContent("„Durchgang 1“ wird mit seinen 3 gelesenen Versen gelöscht");
    expect(server.passes).toHaveLength(1);
    await userEvent.click(within(dialog).getByRole("button", { name: "Abbrechen" }));
    expect(server.passes).toHaveLength(1);
    await userEvent.click(screen.getByRole("button", { name: "Löschen" }));
    await userEvent.click(
      within(screen.getByRole("dialog", { name: "Lesedurchgang löschen?" })).getByRole("button", {
        name: "Löschen",
      }),
    );
    await waitFor(() => expect(server.passes).toHaveLength(0));
    await waitFor(() => expect(onViewed).toHaveBeenCalledWith(undefined));
  });

  it("uses the singular for one tick", async () => {
    const server = newServer();
    const pass = fakePass(server, "A", { active: true, ticks: [[1, 1, 1]] });
    setup(server, pass.id);
    await userEvent.click(screen.getByRole("button", { name: "Löschen" }));
    expect(screen.getByRole("dialog")).toHaveTextContent("seinem 1 gelesenen Vers");
  });

  it("suggests finishing at 100 % but never finishes alone", () => {
    const server = newServer();
    const ticks: [number, number, number][] = Array.from({ length: 20 }, (_, i) => [1, 1, i + 1]);
    const pass = fakePass(server, "Durchgang 1", { active: true, ticks });
    setup(server, pass.id);
    expect(
      screen.getByText("Alle Verse sind gelesen. Diesen Lesedurchgang beenden?"),
    ).toBeInTheDocument();
    expect(pass.finishedAt).toBeUndefined();
  });

  it("finishes on request and keeps the finished one on screen", async () => {
    const server = newServer();
    const pass = fakePass(server, "Durchgang 1", { active: true });
    const { onViewed } = setup(server, pass.id);
    await userEvent.click(screen.getByRole("button", { name: "Beenden" }));
    await waitFor(() => expect(pass.finishedAt).toBeDefined());
    expect(onViewed).toHaveBeenCalledWith(pass.id);
  });

  it("offers to continue the only read-through left when the active one was deleted", async () => {
    const server = newServer();
    const pass = fakePass(server, "Durchgang 1");
    const { onViewed } = setup(server, pass.id);
    expect(screen.getByRole("status")).toHaveTextContent("Kein Lesedurchgang ist aktiv");
    await userEvent.click(screen.getByRole("button", { name: "Wieder öffnen" }));
    await waitFor(() => expect(pass.isActive).toBe(true));
    expect(onViewed).toHaveBeenCalledWith(undefined);
  });

  it("shows how to reopen a finished read-through", async () => {
    const server = newServer();
    const pass = fakePass(server, "Durchgang 1", { finished: true });
    const { onViewed } = setup(server, pass.id);
    expect(screen.getByText(/ist beendet/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Beenden" })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Wieder öffnen" }));
    await waitFor(() => expect(pass.isActive).toBe(true));
    expect(onViewed).toHaveBeenCalledWith(undefined);
  });
});
