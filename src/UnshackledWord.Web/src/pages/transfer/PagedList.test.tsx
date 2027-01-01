import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import "@/i18n";
import { PagedList } from "./PagedList";

const items = Array.from({ length: 60 }, (_, index) => index);

describe("PagedList", () => {
  it("renders the list it folds out further and no other", async () => {
    const first = vi.fn((item: number) => ({ key: String(item), content: `a${item}` }));
    const second = vi.fn((item: number) => ({ key: String(item), content: `b${item}` }));
    render(
      <>
        <PagedList defaultOpen label="A" items={items} row={first} />
        <PagedList defaultOpen label="B" items={items} row={second} />
      </>,
    );
    expect(first).toHaveBeenCalledTimes(50);
    first.mockClear();
    second.mockClear();
    await userEvent.setup().click(screen.getAllByRole("button")[0] as HTMLElement);
    expect(first).toHaveBeenCalledTimes(60);
    expect(second).not.toHaveBeenCalled();
  });
});
