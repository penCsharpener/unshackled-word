import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { Select } from "./Select";

const options = [
  { value: "", label: "All" },
  { value: "a", label: "Alpha" },
  { value: "b", label: "Beta" },
];

describe("Select", () => {
  it("is labelled and shows the selected option", () => {
    render(<Select label="Kind" value="a" onChange={() => {}} options={options} />);
    expect(screen.getByRole("combobox", { name: "Kind:" })).toHaveValue("a");
  });

  it("reports the chosen value", async () => {
    const onChange = vi.fn();
    render(<Select label="Kind" value="" onChange={onChange} options={options} />);
    await userEvent.selectOptions(screen.getByRole("combobox"), "b");
    expect(onChange).toHaveBeenCalledWith("b");
  });

  it("can be disabled", () => {
    render(<Select label="Kind" value="" onChange={() => {}} options={options} disabled />);
    expect(screen.getByRole("combobox")).toBeDisabled();
  });

  it("puts consecutive options of one group into an optgroup", () => {
    render(
      <Select
        label="Model"
        value=""
        onChange={() => {}}
        options={[
          { value: "", label: "Default", group: "Curated" },
          { value: "m2", label: "m2", group: "Curated" },
          { value: "x", label: "x", group: "From your account" },
        ]}
      />,
    );
    const groups = screen.getAllByRole("group");
    expect(groups.map((g) => g.getAttribute("label"))).toEqual(["Curated", "From your account"]);
    expect(groups[0]?.querySelectorAll("option")).toHaveLength(2);
    expect(groups[1]?.textContent).toBe("x");
  });
});
