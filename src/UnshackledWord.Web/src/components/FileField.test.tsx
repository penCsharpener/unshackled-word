import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import "@/i18n";
import { FileField, type FileFieldProps } from "./FileField";

const json = (size = 2048, name = "books.json") =>
  new File(["x".repeat(size)], name, { type: "application/json" });

function Host({
  onChange,
  ...props
}: Partial<FileFieldProps> & { onChange: (file: File | null) => void }) {
  const [file, setFile] = useState<File | null>(null);
  return (
    <FileField
      label="Datei"
      accept=".json"
      maxBytes={4096}
      {...props}
      file={file}
      onChange={(next) => {
        setFile(next);
        onChange(next);
      }}
    />
  );
}

const input = () =>
  document.querySelector<HTMLInputElement>("input[type=file]") as HTMLInputElement;

describe("FileField", () => {
  it("has a labelled file input described by the limit", () => {
    render(<Host onChange={() => {}} />);
    expect(input()).toHaveAttribute("type", "file");
    expect(input()).toHaveAttribute("accept", ".json");
    expect(input()).toHaveAccessibleName("Datei Datei auswählen");
    expect(input()).toHaveAccessibleDescription("Höchstens 4 KB.");
  });

  it("shows name and size of the chosen file and removes it", async () => {
    const onChange = vi.fn();
    render(<Host onChange={onChange} />);
    const file = json();
    await userEvent.upload(input(), file);
    expect(onChange).toHaveBeenLastCalledWith(file);
    expect(screen.getByText("books.json")).toBeInTheDocument();
    expect(screen.getByText("(2 KB)")).toBeInTheDocument();
    expect(input()).toHaveAccessibleName("Datei Andere Datei wählen");

    await userEvent.click(screen.getByRole("button", { name: "Datei entfernen" }));
    expect(onChange).toHaveBeenLastCalledWith(null);
    expect(screen.queryByText("books.json")).not.toBeInTheDocument();
    expect(input()).toHaveFocus();
  });

  it("does not hand on a file that is too large", async () => {
    const onChange = vi.fn();
    render(<Host onChange={onChange} />);
    await userEvent.upload(input(), json(4097));
    expect(onChange).not.toHaveBeenCalled();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Die Datei ist zu groß (5 KB). Erlaubt sind höchstens 4 KB.",
    );
    expect(input()).toHaveAttribute("aria-invalid", "true");
    expect(input()).toHaveAccessibleDescription(/zu groß/);

    await userEvent.upload(input(), json(4096));
    expect(onChange).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("empties the input, so the same file can be chosen again after an error", async () => {
    const onChange = vi.fn();
    const { rerender } = render(
      <FileField label="Datei" accept=".json" maxBytes={4096} file={null} onChange={onChange} />,
    );
    const file = json();
    await userEvent.upload(input(), file);
    expect(input().value).toBe("");
    rerender(
      <FileField
        label="Datei"
        accept=".json"
        maxBytes={4096}
        file={null}
        onChange={onChange}
        error="Das ist keine Exportdatei."
      />,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("Das ist keine Exportdatei.");
    await userEvent.upload(input(), file);
    expect(onChange).toHaveBeenCalledTimes(2);
  });

  it("is reached and opened by keyboard", async () => {
    const onChange = vi.fn();
    render(<Host onChange={onChange} />);
    await userEvent.tab();
    expect(input()).toHaveFocus();
    await userEvent.upload(input(), json());
    await userEvent.tab();
    const remove = screen.getByRole("button", { name: "Datei entfernen" });
    expect(remove).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(onChange).toHaveBeenLastCalledWith(null);
  });

  it("can be disabled and gets touch targets", () => {
    render(
      <FileField
        label="Datei"
        accept=".json"
        maxBytes={20 * 1024 * 1024}
        file={json()}
        onChange={() => {}}
        disabled
        touch
      />,
    );
    expect(input()).toBeDisabled();
    const remove = screen.getByRole("button", { name: "Datei entfernen" });
    expect(remove).toBeDisabled();
    expect(remove).toHaveClass("pointer-coarse:min-h-11");
    expect(input().closest("label")).toHaveClass("pointer-coarse:min-h-11");
    expect(screen.getByText("Höchstens 20 MB.")).toBeInTheDocument();
  });
});
