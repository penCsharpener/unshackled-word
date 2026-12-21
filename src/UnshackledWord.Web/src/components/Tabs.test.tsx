import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Tabs } from "./Tabs";

const tabs = [
  { key: "a", label: "Eins" },
  { key: "b", label: "Zwei" },
];

describe("Tabs", () => {
  it("lets the tabs keep their width and scroll by default", () => {
    render(
      <Tabs label="Test" tabs={tabs} active="a" onChange={() => {}}>
        x
      </Tabs>,
    );
    expect(screen.getByRole("tab", { name: "Eins" })).toHaveClass("shrink-0");
    expect(screen.getByRole("tab", { name: "Eins" })).not.toHaveClass("grow");
  });

  it("fills the row with fit, so a short list needs no scrolling", () => {
    render(
      <Tabs label="Test" tabs={tabs} active="a" onChange={() => {}} fit>
        x
      </Tabs>,
    );
    for (const name of ["Eins", "Zwei"]) {
      expect(screen.getByRole("tab", { name })).toHaveClass("grow", "shrink-0");
    }
  });
});
