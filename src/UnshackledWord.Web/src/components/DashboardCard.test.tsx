import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { DashboardCard, type DashboardCardProps } from "./DashboardCard";

beforeEach(() => i18n.changeLanguage("de").then(() => undefined));

const card = (props: Partial<DashboardCardProps>) => (
  <DashboardCard
    heading="Vokabeln"
    status="success"
    onRetry={() => {}}
    main="24 Karten fällig"
    action={<a href="/learn">Lernen</a>}
    {...props}
  >
    <p>Griechisch</p>
  </DashboardCard>
);

describe("DashboardCard", () => {
  it("shows heading, main line, details and action", () => {
    render(card({}));
    const region = screen.getByRole("region", { name: "Vokabeln" });
    expect(region).toHaveAttribute("aria-busy", "false");
    expect(region).toHaveTextContent("Vokabeln24 Karten fälligGriechischLernen");
  });

  it("keeps the frame and the heading while loading, without the main line", () => {
    render(card({ status: "pending" }));
    expect(screen.getByRole("region", { name: "Vokabeln" })).toHaveAttribute("aria-busy", "true");
    expect(screen.getByText("Wird geladen …")).toBeInTheDocument();
    expect(screen.queryByText("24 Karten fällig")).toBeNull();
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("offers to try again after an error", async () => {
    const onRetry = vi.fn();
    render(card({ status: "error", onRetry }));
    expect(screen.getByRole("alert")).toHaveTextContent("konnten nicht geladen werden");
    expect(screen.queryByText("24 Karten fällig")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });
});
