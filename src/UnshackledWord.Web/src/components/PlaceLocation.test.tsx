import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import type { PlaceLocation as Location } from "@/lib/bible/types";
import { PlaceLocation } from "./PlaceLocation";

const sourceUrl = "https://www.openbible.info/geo/ancient/a70fd5d/nineveh";
const nineveh: Location = {
  certainty: "secure",
  modernName: "Nineveh",
  longitude: 43.1528,
  latitude: 36.3594,
  pointKind: "point",
  candidates: [],
  sourceUrl,
};
const candidate = (modernName: string, score: number) => ({ modernName, score });

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

describe("PlaceLocation", () => {
  it("names a secure place and links the map and the source in a new tab", () => {
    const { container } = render(<PlaceLocation location={nineveh} />);
    expect(container).toHaveTextContent("Heute: Nineveh");
    const map = screen.getByRole("link", { name: "Auf OpenStreetMap öffnen" });
    expect(map).toHaveAttribute(
      "href",
      "https://www.openstreetmap.org/?mlat=36.3594&mlon=43.1528#map=13/36.3594/43.1528",
    );
    const source = screen.getByRole("link", { name: "Quelle: OpenBible.info (CC BY 4.0)" });
    expect(source).toHaveAttribute("href", sourceUrl);
    for (const link of [map, source]) {
      expect(link).toHaveAttribute("target", "_blank");
      expect(link.getAttribute("rel")).toContain("noreferrer");
    }
  });

  it("does not call the middle of a search area today's name", () => {
    const area: Location = {
      ...nineveh,
      modernName: "Nippur",
      pointKind: "center",
      radiusMeters: 50_000,
    };
    const { container, rerender } = render(<PlaceLocation location={area} compact />);
    expect(container).toHaveTextContent(/^Im Umkreis von 50 km um Nippur$/);
    rerender(<PlaceLocation location={{ ...area, radiusMeters: 500 }} compact />);
    expect(container).toHaveTextContent("Im Umkreis von 500 m um Nippur");
  });

  it("says that a place lies in a settlement, and gives no name where the point stands for a region", () => {
    const gate: Location = { ...nineveh, modernName: "Jerusalem", pointKind: "settlement" };
    const { container, rerender } = render(<PlaceLocation location={gate} compact />);
    expect(container).toHaveTextContent(/^In Jerusalem$/);
    rerender(
      <PlaceLocation
        location={{ ...nineveh, modernName: undefined, pointKind: "region" }}
        compact
      />,
    );
    expect(container).toHaveTextContent(/^Ungefähre Lage bekannt$/);
  });

  it("opens a region on OpenStreetMap without a marker", () => {
    render(<PlaceLocation location={{ ...nineveh, pointKind: "region" }} />);
    expect(screen.getByRole("link", { name: "Auf OpenStreetMap öffnen" })).toHaveAttribute(
      "href",
      "https://www.openstreetmap.org/#map=8/36.3594/43.1528",
    );
  });

  it("names up to three different suggestions of a disputed place, without a map link", () => {
    const candidates = [
      candidate("Ras et Tahuneh", 400),
      candidate("Ras et Tahuneh", 300),
      candidate("Khirbet es Samra", 200),
      candidate("Ras ez Zeimara", 100),
      candidate("Fourth", 50),
    ];
    const { container } = render(
      <PlaceLocation location={{ certainty: "disputed", candidates, sourceUrl }} />,
    );
    expect(container).toHaveTextContent(
      "Lage umstritten. Vorschläge: Ras et Tahuneh, Khirbet es Samra, Ras ez Zeimara",
    );
    expect(container).not.toHaveTextContent("Fourth");
    expect(screen.getAllByRole("link")).toHaveLength(1);
  });

  it("says that a location is unknown, but gives the name when only the point is missing", () => {
    const unknown: Location = { certainty: "unknown", candidates: [], sourceUrl };
    const { container, rerender } = render(<PlaceLocation location={unknown} />);
    expect(container).toHaveTextContent("Lage unbekannt");
    rerender(<PlaceLocation location={{ ...unknown, modernName: "Tel Azeqa" }} />);
    expect(container).toHaveTextContent("Heute: Tel Azeqa");
    expect(screen.getAllByRole("link")).toHaveLength(1);
  });

  it("shows only the text when compact, in English too", async () => {
    await i18n.changeLanguage("en");
    const { container } = render(<PlaceLocation location={nineveh} compact />);
    expect(container).toHaveTextContent(/^Today: Nineveh$/);
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("opens the map of a named place on demand, but offers none off the map", async () => {
    const withMap = (location: Location) => (
      <QueryClientProvider client={new QueryClient()}>
        <PlaceLocation location={location} name="Nineveh" />
      </QueryClientProvider>
    );
    const { rerender } = render(withMap(nineveh));
    expect(screen.queryByRole("img")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Karte anzeigen" }));
    expect(screen.getByRole("img", { name: "Karte mit Nineveh" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Karte ausblenden" }));
    expect(screen.queryByRole("img")).toBeNull();
    rerender(withMap({ ...nineveh, longitude: -4.35, latitude: 40.21 }));
    expect(screen.queryByRole("button")).toBeNull();
  });
});
