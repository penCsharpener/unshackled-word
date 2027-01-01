import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ADMIN_ACTIONS, type AdminLogItem, logDetails } from "@/lib/admin/log";
import { json, me, renderWithAuth, stubApi } from "@/test/authHelpers";
import { AdminLogPage } from "./AdminLogPage";

const admin = { ...me, roles: ["user", "admin"] };

const entry = (over: Partial<AdminLogItem>): AdminLogItem => ({
  id: 1,
  createdAt: "2026-09-02T10:15:00Z",
  action: "user_deactivated",
  actorUserId: 1,
  actorDisplayName: "Ada",
  targetUserId: 4,
  targetDisplayName: "Paul",
  details: { reason: "Spam" },
  ...over,
});

const log = (items: AdminLogItem[], total = items.length) => ({
  items,
  total,
  page: 1,
  pageSize: 50,
});

const userList = {
  items: [
    {
      id: 4,
      email: "paul@example.org",
      displayName: "Paul",
      roles: ["user"],
      status: "deactivated",
      createdAt: "2026-06-01T00:00:00Z",
    },
    {
      id: 6,
      email: "ai@local",
      displayName: "AI · Anthropic",
      roles: ["ai"],
      status: "ai",
      createdAt: "2026-09-12T00:00:00Z",
    },
  ],
  total: 2,
  page: 1,
  pageSize: 200,
};

beforeEach(() => i18n.changeLanguage("en"));
afterEach(() => vi.unstubAllGlobals());

describe("AdminLogPage", () => {
  it("lists time, actor, action, target and details with a link to the target", async () => {
    stubApi({
      "GET /auth/me": () => json(admin),
      "GET /admin/users?page=1&pageSize=200": () => json(userList),
      "GET /admin/log?page=1&pageSize=50": () =>
        json(
          log([
            entry({}),
            entry({
              id: 2,
              action: "invite_created",
              targetUserId: undefined,
              targetDisplayName: undefined,
              inviteCodeId: 3,
              details: undefined,
            }),
          ]),
        ),
    });
    renderWithAuth(<AdminLogPage />);
    const table = await screen.findByRole("table");
    expect(table).toHaveTextContent("Ada");
    expect(table).toHaveTextContent("Deactivated");
    expect(table).toHaveTextContent("reason: Spam");
    expect(table).toHaveTextContent("Invite code created");
    expect(table).toHaveTextContent("Invite code #3");
    expect(screen.getByRole("link", { name: "Paul" })).toHaveAttribute("href", "/admin/users/4");
  });

  it("reads the userId filter from the query string and sends it to the API", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json(admin),
      "GET /admin/users?page=1&pageSize=200": () => json(userList),
      "GET /admin/log?userId=4&page=1&pageSize=50": () => json(log([entry({})])),
    });
    renderWithAuth(<AdminLogPage />, "/admin/log?userId=4");
    await screen.findByRole("link", { name: "Paul" });
    expect(screen.getByRole("combobox", { name: /^Affected user/ })).toHaveValue("4");
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/admin/log?userId=4&page=1&pageSize=50",
      expect.anything(),
    );
  });

  it("refetches with the chosen action filter", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json(admin),
      "GET /admin/users?page=1&pageSize=200": () => json(userList),
      "GET /admin/log?page=1&pageSize=50": () => json(log([entry({})])),
      "GET /admin/log?action=role_granted&page=1&pageSize=50": () => json(log([])),
    });
    renderWithAuth(<AdminLogPage />);
    await screen.findByRole("link", { name: "Paul" });
    await userEvent.selectOptions(
      screen.getByRole("combobox", { name: /^Action/ }),
      "role_granted",
    );
    expect(await screen.findByText("No entries for these filters.")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/admin/log?action=role_granted&page=1&pageSize=50",
      expect.anything(),
    );
  });

  it("labels the TSK suggestion actions (roadmap 0024.6f) and offers them in the filter, de and en", async () => {
    const items = [
      entry({ id: 5, action: "tsk_proposal_accepted", details: { proposalId: 12 } }),
      entry({ id: 6, action: "tsk_proposal_rejected", details: { proposalId: 13 } }),
    ];
    const fetchMock = stubApi({
      "GET /auth/me": () => json(admin),
      "GET /admin/users?page=1&pageSize=200": () => json(userList),
      "GET /admin/log?page=1&pageSize=50": () => json(log(items)),
      "GET /admin/log?action=tsk_proposal_rejected&page=1&pageSize=50": () =>
        json(log([items[1] as AdminLogItem])),
    });
    renderWithAuth(<AdminLogPage />);
    const table = await screen.findByRole("table");
    expect(table).toHaveTextContent("TSK suggestion accepted");
    expect(table).toHaveTextContent("TSK suggestion rejected");
    const filter = screen.getByRole("combobox", { name: /^Action/ });
    expect(screen.getByRole("option", { name: "TSK suggestion accepted" })).toHaveValue(
      "tsk_proposal_accepted",
    );
    await userEvent.selectOptions(filter, "tsk_proposal_rejected");
    await vi.waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/admin/log?action=tsk_proposal_rejected&page=1&pageSize=50",
        expect.anything(),
      ),
    );
    await i18n.changeLanguage("de");
    await vi.waitFor(() =>
      expect(screen.getByRole("table")).toHaveTextContent("TSK-Vorschlag abgelehnt"),
    );
    expect(screen.getByRole("option", { name: "TSK-Vorschlag angenommen" })).toBeInTheDocument();
  });

  it("labels the AI key actions (roadmap 0032.3f) with profile details only, de and en", async () => {
    const items = [
      entry({ id: 7, action: "ai_key_set", details: { profile: "ollama", replaced: false } }),
      entry({ id: 8, action: "ai_key_removed", details: { profile: "ollama" } }),
      entry({ id: 9, action: "ai_keys_rewrapped", details: { rewrapped: 3, failed: 0 } }),
    ];
    stubApi({
      "GET /auth/me": () => json(admin),
      "GET /admin/users?page=1&pageSize=200": () => json(userList),
      "GET /admin/log?page=1&pageSize=50": () => json(log(items)),
    });
    renderWithAuth(<AdminLogPage />);
    const table = await screen.findByRole("table");
    expect(table).toHaveTextContent("AI key stored");
    expect(table).toHaveTextContent("profile: ollama; replaced: false");
    expect(table).toHaveTextContent("AI key removed");
    expect(table).toHaveTextContent("AI keys re-encrypted");
    expect(screen.getByRole("option", { name: "AI key stored" })).toHaveValue("ai_key_set");
    await i18n.changeLanguage("de");
    await vi.waitFor(() =>
      expect(screen.getByRole("table")).toHaveTextContent("KI-Schlüssel hinterlegt"),
    );
    expect(screen.getByRole("table")).toHaveTextContent("KI-Schlüssel entfernt");
  });

  it("shows the forbidden note to non-admins without calling the log API", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["user", "maintainer"] }),
    });
    renderWithAuth(<AdminLogPage />);
    expect(await screen.findByRole("alert")).toHaveTextContent("You do not have access");
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes("/admin/log"))).toBe(false);
  });
});

describe("admin log: printed editions", () => {
  const data = { name: "Alt", linesPerColumn: 50, isbns: ["9783417253368"] };

  it("has a label for every action of the editions", () => {
    for (const lang of ["de", "en"]) {
      for (const action of [
        "created",
        "updated",
        "deleted",
        "accepted",
        "rejected",
        "proposal_accepted",
        "proposal_rejected",
      ]) {
        const name = `print_layout_${action}`;
        expect(ADMIN_ACTIONS).toContain(name);
        expect(i18n.exists(`admin.log.actions.${name}`, { lng: lang })).toBe(true);
      }
    }
  });

  it("shows the changed fields of a library entry and the fields of a merged one", () => {
    expect(
      logDetails({
        action: "library_entry_updated",
        details: {
          entity: "author",
          id: 3,
          before: { lastName: "Newton", firstName: "Jon" },
          after: { lastName: "Newton", firstName: "John" },
        },
      }),
    ).toBe("entity: author; id: 3; firstName: Jon → John");
    expect(
      logDetails({
        action: "library_entry_merged",
        details: { entity: "publisher", id: 3, intoId: 4, before: { name: "Banner" } },
      }),
    ).toBe("entity: publisher; id: 3; intoId: 4; name: Banner");
    expect(
      logDetails({
        action: "library_entry_deleted",
        details: { entity: "book", id: 7, before: { title: "Ethik" }, after: null },
      }),
    ).toBe("entity: book; id: 7; title: Ethik");
  });

  it("gives the numbers of an import without its lists of ids", () => {
    const ids = Array.from({ length: 5000 }, (_, index) => index + 1);
    expect(ADMIN_ACTIONS).toContain("library_imported");
    expect(
      logDetails({
        action: "library_imported",
        details: {
          books: 4,
          authors: 3,
          publishers: 1,
          dropped: 2,
          bookIds: ids,
          authorIds: ids,
          publisherIds: ids,
        },
      }),
    ).toBe("books: 4; authors: 3; publishers: 1; dropped: 2");
  });

  it("lists only what changed, and the fields of a new edition", () => {
    expect(
      logDetails({
        action: "print_layout_updated",
        details: { printLayoutId: 3, before: data, after: { ...data, name: "Neu" } },
      }),
    ).toBe("printLayoutId: 3; name: Alt → Neu");
    expect(
      logDetails({
        action: "print_layout_created",
        details: { printLayoutId: 3, after: data },
      }),
    ).toBe("printLayoutId: 3; name: Alt; linesPerColumn: 50; isbns: 9783417253368");
    expect(
      logDetails({
        action: "print_layout_rejected",
        details: { printLayoutId: 3, reason: "Doppelt" },
      }),
    ).toBe("printLayoutId: 3; reason: Doppelt");
  });
});
