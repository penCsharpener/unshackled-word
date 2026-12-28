import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ColorLayerLegend } from "./ColorLayerLegend";

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(cleanup);

it("says that few words of the Septuagint are linked, only when told and loaded", () => {
  const note = "In der LXX sind erst wenige Wörter verknüpft.";
  const props = { name: "Namen", styles: [], onRetry: vi.fn() };
  const { rerender } = render(<ColorLayerLegend {...props} status="ready" fewLxxLinks />);
  expect(screen.getByText(note)).toBeVisible();
  rerender(<ColorLayerLegend {...props} status="loading" fewLxxLinks />);
  expect(screen.queryByText(note)).toBeNull();
  rerender(<ColorLayerLegend {...props} status="ready" />);
  expect(screen.queryByText(note)).toBeNull();
});
