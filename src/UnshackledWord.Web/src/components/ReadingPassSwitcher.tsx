import { type FormEvent, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { describeApiError } from "@/lib/api";
import type { ReadingPass } from "@/lib/reading/api";
import { useReadingPassActions } from "@/lib/reading/queries";
import { Button } from "./Button";
import { Dialog } from "./Dialog";
import { FormError } from "./FormError";
import { Select } from "./Select";
import { TextField } from "./TextField";

export interface ReadingPassSwitcherProps {
  /** own read-throughs, oldest first */
  passes: readonly ReadingPass[];
  /** the read-through that is shown; undefined when there is none */
  viewedId?: number;
  /**
   * The shown read-through changed: `undefined` means "the active one" (after choosing, creating or deleting), an id
   * shows a finished one.
   */
  onViewed: (id: number | undefined) => void;
}

type DialogKind = "create" | "rename" | "delete";

const NAME_MAX = 80;

/**
 * Read-throughs ("Lesedurchgänge", roadmap 0038.4f): choose one (activates it, a finished one is
 * only shown until "Wieder öffnen"), start a new one, rename, finish, reopen
 * and delete. Deleting asks first and names the number of ticks. At 100 % it only suggests finishing.
 */
export function ReadingPassSwitcher({ passes, viewedId, onViewed }: ReadingPassSwitcherProps) {
  const { t } = useTranslation();
  const { create, update, remove } = useReadingPassActions();
  const [dialog, setDialog] = useState<DialogKind>();
  const [name, setName] = useState("");
  const [problem, setProblem] = useState("");
  const nameInput = useRef<HTMLInputElement>(null);
  const formId = useId();

  const viewed = passes.find((pass) => pass.id === viewedId);
  const finished = viewed?.finishedAt !== undefined;
  const nothingActive = passes.length > 0 && !passes.some((pass) => pass.isActive);
  const complete = viewed?.isActive && viewed.readVerses >= viewed.totalVerses;
  const busy = create.isPending || update.isPending || remove.isPending;

  const open = (kind: DialogKind) => {
    setProblem("");
    setName(
      kind === "create"
        ? t("reading.pass.defaultName", { n: passes.length + 1 })
        : kind === "rename"
          ? (viewed?.name ?? "")
          : "",
    );
    setDialog(kind);
  };
  const close = () => setDialog(undefined);
  const fail = (error: unknown) => setProblem(describeApiError(error, t("reading.pass.error")));

  const change = (id: number, patch: { active?: true; finished?: true }, then: () => void) => {
    setProblem("");
    update.mutate({ id, patch }, { onSuccess: then, onError: fail });
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const trimmed = name.trim();
    if (trimmed.length < 1 || trimmed.length > NAME_MAX) {
      setProblem(t("reading.pass.nameInvalid"));
      return;
    }
    const done = () => {
      close();
      onViewed(undefined);
    };
    if (dialog === "create") create.mutate(trimmed, { onSuccess: done, onError: fail });
    else if (viewed)
      update.mutate(
        { id: viewed.id, patch: { name: trimmed } },
        { onSuccess: close, onError: fail },
      );
  };

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-2">
        {passes.length === 0 ? (
          <p className="min-w-0 flex-1 text-sm text-fg-muted">{t("reading.pass.none")}</p>
        ) : (
          <Select
            label={t("reading.pass.label")}
            value={String(viewed?.id ?? "")}
            disabled={busy}
            onChange={(value) => {
              const pass = passes.find((p) => p.id === Number(value));
              if (!pass || pass.id === viewed?.id) return;
              setProblem("");
              if (pass.isActive) onViewed(undefined);
              // reopening would drop its end date, so that takes the button
              else if (pass.finishedAt) onViewed(pass.id);
              else change(pass.id, { active: true }, () => onViewed(undefined));
            }}
            options={passes.map((pass) => ({
              value: String(pass.id),
              label: pass.finishedAt
                ? `${pass.name} (${t("reading.pass.finishedSuffix")})`
                : pass.name,
            }))}
            className="min-w-0 max-sm:basis-full sm:flex-1 font-sans"
          />
        )}
        <Button size="sm" disabled={busy} onClick={() => open("create")}>
          {t("reading.pass.new")}
        </Button>
        {viewed && (
          <>
            <Button size="sm" variant="ghost" disabled={busy} onClick={() => open("rename")}>
              {t("reading.pass.rename")}
            </Button>
            {/* also for one that is neither active nor finished, e.g. after the active one was deleted */}
            {!viewed.isActive ? (
              <Button
                size="sm"
                variant="primary"
                disabled={busy}
                onClick={() => change(viewed.id, { active: true }, () => onViewed(undefined))}
              >
                {t("reading.pass.reopen")}
              </Button>
            ) : (
              <Button
                size="sm"
                variant={complete ? "primary" : "ghost"}
                disabled={busy}
                onClick={() => change(viewed.id, { finished: true }, () => onViewed(viewed.id))}
              >
                {t("reading.pass.finish")}
              </Button>
            )}
            <Button size="sm" variant="ghost" disabled={busy} onClick={() => open("delete")}>
              {t("reading.pass.delete")}
            </Button>
          </>
        )}
      </div>
      {complete && (
        <p role="status" className="text-sm text-fg-muted">
          {t("reading.pass.suggestFinish")}
        </p>
      )}
      {finished && (
        <p role="status" className="text-sm text-fg-muted">
          {t("reading.overview.finishedNote")}
        </p>
      )}
      {nothingActive && !finished && (
        <p role="status" className="text-sm text-fg-muted">
          {t("reading.pass.noneActive")}
        </p>
      )}
      {dialog === undefined && <FormError message={problem} />}

      <Dialog
        open={dialog === "create" || dialog === "rename"}
        onClose={close}
        dismissible={!busy}
        title={t(dialog === "rename" ? "reading.pass.renameTitle" : "reading.pass.newTitle")}
        initialFocusRef={nameInput}
        footer={
          <>
            <Button variant="ghost" disabled={busy} onClick={close}>
              {t("reading.pass.cancel")}
            </Button>
            <Button type="submit" form={formId} variant="primary" disabled={busy}>
              {t(dialog === "rename" ? "reading.pass.save" : "reading.pass.create")}
            </Button>
          </>
        }
      >
        <form id={formId} onSubmit={submit} className="flex flex-col gap-3">
          <TextField
            label={t("reading.pass.name")}
            value={name}
            onChange={setName}
            inputRef={nameInput}
            maxLength={NAME_MAX}
            required={false}
            autoComplete="off"
          />
          <FormError message={problem} />
        </form>
      </Dialog>

      <Dialog
        open={dialog === "delete"}
        onClose={close}
        dismissible={!busy}
        title={t("reading.pass.deleteTitle")}
        footer={
          <>
            <Button variant="ghost" disabled={busy} onClick={close}>
              {t("reading.pass.cancel")}
            </Button>
            <Button
              variant="primary"
              disabled={busy}
              onClick={() =>
                viewed &&
                remove.mutate(viewed.id, {
                  onSuccess: () => {
                    close();
                    onViewed(undefined);
                  },
                  onError: fail,
                })
              }
            >
              {t("reading.pass.delete")}
            </Button>
          </>
        }
      >
        <p>
          {t("reading.pass.deleteBody", {
            name: viewed?.name ?? "",
            count: viewed?.readVerses ?? 0,
          })}
        </p>
        <FormError message={problem} />
      </Dialog>
    </div>
  );
}
