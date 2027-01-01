import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { PickerEntry } from "@/components/CreatablePicker";
import { authorEntry, publisherEntry } from "@/lib/library/form";
import type { Author, Counted, NameKind, Publisher } from "@/lib/library/types";
import { CorrectName } from "./CorrectName";
import { DeleteName } from "./DeleteName";
import { MergeDialog } from "./MergeDialog";

type Open = { type: "correct" } | { type: "delete" } | { type: "merge"; other?: PickerEntry };

/** An author or publisher with its actions. The open dialog is state of its row, so the list stays as it is. */
export const NameRow = memo(function NameRow({
  kind,
  entry,
}: {
  kind: NameKind;
  entry: Counted<Author> | Counted<Publisher>;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<Open | null>(null);
  const shown = "name" in entry ? publisherEntry(entry) : authorEntry(entry);
  const close = () => setOpen(null);
  const action = (label: string) => `${label}: ${shown.label}`;

  return (
    <li className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-surface p-3">
      <span className="flex min-w-0 flex-col">
        <span className="font-semibold">{shown.label}</span>
        <span className="text-sm text-fg-muted">
          {[shown.detail, t("library.books", { count: entry.bookCount })]
            .filter(Boolean)
            .join(" · ")}
        </span>
      </span>
      <span className="flex flex-wrap gap-2">
        <Button
          size="sm"
          aria-label={action(t("library.manage.correct"))}
          onClick={() => setOpen({ type: "correct" })}
        >
          {t("library.manage.correct")}
        </Button>
        <Button
          size="sm"
          aria-label={action(t("library.manage.merge"))}
          onClick={() => setOpen({ type: "merge" })}
        >
          {t("library.manage.merge")}
        </Button>
        {entry.bookCount === 0 && (
          <Button
            size="sm"
            aria-label={action(t("library.delete"))}
            onClick={() => setOpen({ type: "delete" })}
          >
            {t("library.delete")}
          </Button>
        )}
      </span>
      {open?.type === "correct" && (
        <CorrectName
          entry={entry}
          onClose={close}
          onMerge={(other) => setOpen({ type: "merge", other })}
        />
      )}
      {open?.type === "delete" && (
        <DeleteName kind={kind} id={entry.id} name={shown.label} onClose={close} />
      )}
      {open?.type === "merge" && (
        <MergeDialog kind={kind} subject={shown} initialOther={open.other} onClose={close} />
      )}
    </li>
  );
});
