import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { bibleApi } from "@/lib/bible/api";
import type { ChapterPlace } from "@/lib/bible/types";
import { ChapterPlaces } from "./ChapterPlaces";

const secure = (
  id: string,
  name: string,
  verses: number[],
  longitude: number,
  latitude: number,
): ChapterPlace => ({
  id,
  name,
  verses,
  location: {
    certainty: "secure",
    modernName: `Modern ${name}`,
    longitude,
    latitude,
    pointKind: "point",
    candidates: [],
    sourceUrl: `https://www.openbible.info/geo/ancient/${id}`,
  },
});
const PERGA = secure("p1", "Perga", [13, 14], 30.85, 36.96);
const PAPHOS = secure("p2", "Paphos", [6], 32.4, 34.76);
const ICONIUM = secure("p3", "Iconium", [51], 32.49, 37.87);
const JERUSALEM = secure("p4", "Jerusalem", [27], 35.23, 31.78);
const OPHIR: ChapterPlace = {
  id: "p5",
  name: "Ophir",
  verses: [1],
  location: {
    certainty: "disputed",
    candidates: [{ modernName: "Oman", score: 300 }],
    sourceUrl: "https://www.openbible.info/geo/ancient/p5",
  },
};

function show(places: ChapterPlace[], inSheet = false) {
  vi.spyOn(bibleApi, "chapterPlaces").mockResolvedValue({ bibleBookId: 44, chapter: 13, places });
  const onVerse = vi.fn();
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ChapterPlaces
        bookId={44}
        chapter={13}
        chapterLabel="Apostelgeschichte 13"
        onVerse={onVerse}
        inSheet={inSheet}
      />
    </QueryClientProvider>,
  );
  return onVerse;
}

const list = async () => within(await screen.findByRole("list"));
const map = () =>
  within(screen.getByRole("group", { name: "Karte der Orte in Apostelgeschichte 13" }));

beforeEach(async () => {
  vi.restoreAllMocks();
  await i18n.changeLanguage("de");
});

describe("ChapterPlaces", () => {
  it("marks a place from the list on the map and the other way round", async () => {
    show([PERGA, PAPHOS, ICONIUM]);
    await userEvent.click((await list()).getByRole("button", { name: "Perga" }));
    expect(map().getByRole("button", { name: "Perga" })).toHaveAttribute("aria-pressed", "true");
    await userEvent.click(map().getByRole("button", { name: "Paphos" }));
    const entries = await list();
    expect(entries.getByRole("button", { name: "Paphos" })).toHaveAttribute("aria-pressed", "true");
    expect(entries.getByRole("button", { name: "Perga" })).toHaveAttribute("aria-pressed", "false");
  });

  it("goes to a chosen verse", async () => {
    const onVerse = show([PERGA], true);
    await userEvent.click(await screen.findByRole("button", { name: "Zu Vers 14" }));
    expect(onVerse).toHaveBeenCalledExactlyOnceWith(14, true);
  });

  it("starts with the section of most places and brings the one of a chosen place", async () => {
    show([PERGA, PAPHOS, ICONIUM, JERUSALEM]);
    await list();
    const israel = screen.getByRole("button", { name: "Israel" });
    expect(israel).toHaveAttribute("aria-pressed", "false");
    await userEvent.click(israel);
    expect(map().getAllByRole("button")).toHaveLength(1);
    await userEvent.click((await list()).getByRole("button", { name: "Perga" }));
    expect(israel).toHaveAttribute("aria-pressed", "false");
    expect(map().getByRole("button", { name: "Perga" })).toBeInTheDocument();
  });

  it("lists a place without a point as text and then shows no map", async () => {
    show([OPHIR]);
    expect(await screen.findByText("Ophir")).toBeInTheDocument();
    expect(screen.getByText("Oman")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Ophir" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Israel" })).toBeNull();
    expect(
      screen.getAllByRole("link", { name: "Quelle: OpenBible.info (CC BY 4.0)" }),
    ).toHaveLength(1);
  });

  it("says when the chapter has no places, and when they could not be loaded", async () => {
    show([]);
    expect(
      await screen.findByText("Für dieses Kapitel sind keine Orte hinterlegt."),
    ).toBeInTheDocument();
    vi.spyOn(bibleApi, "chapterPlaces").mockRejectedValue(new Error("down"));
    render(
      <QueryClientProvider
        client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
      >
        <ChapterPlaces bookId={1} chapter={1} chapterLabel="1. Mose 1" onVerse={vi.fn()} />
      </QueryClientProvider>,
    );
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Die Orte konnten nicht geladen werden.",
    );
  });

  it("choosing a place re-renders only the old and the new entry (render count)", async () => {
    const reads = new Map<string, number>();
    // only the entry reads the verses of its place
    const counted = [PERGA, PAPHOS, ICONIUM, JERUSALEM].map((place) => ({
      ...place,
      get verses() {
        reads.set(place.name, (reads.get(place.name) ?? 0) + 1);
        return place.verses;
      },
    }));
    show(counted);
    const entries = await list();
    await userEvent.click(entries.getByRole("button", { name: "Perga" }));
    reads.clear();
    await userEvent.click(entries.getByRole("button", { name: "Iconium" }));
    expect([...reads.entries()].toSorted()).toEqual([
      ["Iconium", 1],
      ["Perga", 1],
    ]);
  });
});
