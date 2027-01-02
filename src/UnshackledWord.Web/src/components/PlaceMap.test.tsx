import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render as renderPlain, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { type ReactElement, useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { MapPlace } from "@/lib/bible/places";
import { PlaceMap } from "./PlaceMap";

const render = (ui: ReactElement) =>
  renderPlain(<QueryClientProvider client={new QueryClient()}>{ui}</QueryClientProvider>);

const place = (key: string, over: Partial<MapPlace> = {}): MapPlace => ({
  key,
  name: `Place ${key}`,
  longitude: 35.2,
  latitude: 31.8,
  pointKind: "point",
  ...over,
});

/** A place that counts how often its name is read, which each render of its marker does once. */
function counted(key: string) {
  const renders = vi.fn();
  const { name, ...rest } = place(key);
  const result = Object.defineProperty({ ...rest } as MapPlace, "name", {
    get: () => {
      renders();
      return name;
    },
  });
  return { place: result, renders };
}

function Owner({ places }: { places: MapPlace[] }) {
  const [active, setActive] = useState("a");
  return (
    <PlaceMap
      places={places}
      section="israel"
      label="Karte"
      activeKey={active}
      onSelect={setActive}
    />
  );
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

describe("PlaceMap", () => {
  it("draws a pin for a point, a circle for a search area and only the name for a region", () => {
    const { container, rerender } = render(
      <PlaceMap places={[place("a")]} section="israel" label="Karte" />,
    );
    const marker = () => container.querySelector('[role="img"]') as Element;
    expect(screen.getByRole("img", { name: "Karte" })).toHaveTextContent("Place a");
    expect(marker().querySelectorAll("circle")).toHaveLength(1);
    const show = (p: MapPlace) =>
      rerender(
        <QueryClientProvider client={new QueryClient()}>
          <PlaceMap places={[p]} section="israel" label="Karte" />
        </QueryClientProvider>,
      );
    show(place("b", { pointKind: "center", radiusMeters: 10_000 }));
    expect(marker().querySelectorAll("circle")).toHaveLength(0);
    expect(marker().querySelectorAll("ellipse")).toHaveLength(1);
    show(place("c", { pointKind: "region" }));
    expect(marker().querySelectorAll("circle, ellipse")).toHaveLength(0);
    expect(marker().querySelector("text")).toHaveTextContent("Place c");
  });

  it("loads the outlines and leaves out places of another section", async () => {
    const { container } = render(
      <PlaceMap places={[place("a", { longitude: 12.5 })]} section="israel" label="Karte" />,
    );
    expect(screen.queryByText("Place a")).toBeNull();
    await vi.waitFor(() => expect(container.querySelectorAll("path")).toHaveLength(3));
  });

  it("choosing a place re-renders only the old and the new marker (render count)", async () => {
    const all = ["a", "b", "c", "d"].map(counted);
    const places = all.map((c) => c.place);
    const { container } = render(<Owner places={places} />);
    await vi.waitFor(() => expect(container.querySelectorAll("path")).toHaveLength(3));
    for (const { renders } of all) renders.mockClear();
    await userEvent.click(screen.getByRole("button", { name: "Place c" }));
    expect(screen.getByRole("button", { name: "Place c" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "Place a" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
    // the map itself reads every name once to find those that fit
    expect(all.map(({ renders }) => renders.mock.calls.length - 1)).toEqual([1, 0, 1, 0]);
  });

  it("names only the marked one of many places", () => {
    const places = Array.from({ length: 13 }, (_, i) => place(String(i)));
    const { container } = render(
      <PlaceMap places={places} section="israel" label="Karte" activeKey="3" onSelect={vi.fn()} />,
    );
    const names = [...container.querySelectorAll("text")].map((text) => text.textContent);
    expect(names).toEqual(["Place 3"]);
  });
});
