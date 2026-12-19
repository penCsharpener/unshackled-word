import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import type { FormContext } from "@/lib/grammar/paradigm";
import {
  useGrammarAdditions,
  useRemoveGrammarAddition,
  useReviewGrammarAddition,
} from "@/lib/grammar/queries";
import { AddFormDialog } from "./AddFormDialog";

export interface AddedFormBodyProps {
  lemmaKey: string;
  language: string;
  variants: string[];
  form: FormContext;
  /** Closes the verse panel (after a form was changed or removed). */
  onClose: () => void;
}

/**
 * Body of the panel of a form that a maintainer added (roadmap 0037.6bf): no verses, a note that no text attests it and, for
 * maintainers, its source with "Bearbeiten" and "Entfernen" (with a confirm). An AI proposal (0037.10f) has "Übernehmen",
 * "Bearbeiten" (saved confirmed) and "Verwerfen" (with a confirm) instead.
 */
export function AddedFormBody({ lemmaKey, language, variants, form, onClose }: AddedFormBodyProps) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const maintainer = hasWriteRole(user);
  const additions = useGrammarAdditions(lemmaKey, maintainer);
  const remove = useRemoveGrammarAddition(lemmaKey);
  const review = useReviewGrammarAddition(lemmaKey);
  const [editing, setEditing] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState("");
  const proposal = form.status === "proposed";
  const addition = additions.data?.find(
    (a) =>
      a.status !== "rejected" &&
      (a.status === "proposed") === proposal &&
      a.code === form.code &&
      a.formKey === form.formKey &&
      (a.suffix ?? "") === (form.suffix ?? ""),
  );

  const confirmRemove = async () => {
    if (!addition) return;
    setError("");
    try {
      await remove.mutateAsync(addition.id);
      setConfirming(false);
      onClose();
    } catch (failure) {
      setError(describeApiError(failure, t("grammar.add.removeFailed")));
    }
  };

  const confirmProposal = async () => {
    if (!addition) return;
    setError("");
    try {
      await review.mutateAsync({ id: addition.id, action: "confirm" });
      onClose();
    } catch (failure) {
      setError(describeApiError(failure, t("grammar.add.reviewFailed")));
    }
  };

  const confirmReject = async () => {
    if (!addition) return;
    setError("");
    try {
      await review.mutateAsync({ id: addition.id, action: "reject" });
      setConfirming(false);
      onClose();
    } catch (failure) {
      setError(describeApiError(failure, t("grammar.add.reviewFailed")));
    }
  };

  const pending = remove.isPending || review.isPending;
  return (
    <div className="grid gap-3">
      <p className="rounded-md border border-border bg-surface-muted p-3 text-sm">
        {t(proposal ? "grammar.panel.proposedAddedNote" : "grammar.panel.addedNote")}
      </p>
      {addition?.source ? (
        <p className="text-sm text-fg-muted">
          {t("grammar.panel.addedSource", { source: addition.source })}
        </p>
      ) : null}
      {maintainer && additions.isError ? <FormError message={t("grammar.add.loadFailed")} /> : null}
      {maintainer && addition ? (
        <div className="flex flex-wrap gap-2">
          {proposal ? (
            <Button variant="primary" onClick={confirmProposal} disabled={pending}>
              {t("grammar.add.confirm")}
            </Button>
          ) : null}
          <Button onClick={() => setEditing(true)} disabled={pending}>
            {t("grammar.add.edit")}
          </Button>
          <Button
            onClick={() => {
              setError("");
              setConfirming(true);
            }}
            disabled={pending}
          >
            {t(proposal ? "grammar.add.reject" : "grammar.add.remove")}
          </Button>
        </div>
      ) : null}
      {!confirming ? <FormError message={error} /> : null}
      {editing && addition ? (
        <AddFormDialog
          lemmaKey={lemmaKey}
          language={language}
          variants={variants}
          variant={null}
          fixedCode={null}
          addition={addition}
          onClose={() => setEditing(false)}
          onSaved={onClose}
        />
      ) : null}
      {confirming ? (
        <Dialog
          open
          onClose={() => setConfirming(false)}
          title={t(proposal ? "grammar.add.rejectTitle" : "grammar.add.removeTitle")}
          description={t(proposal ? "grammar.add.rejectConfirm" : "grammar.add.removeConfirm", {
            form: form.form,
          })}
          dismissible={!pending}
        >
          <div className="grid gap-3">
            <FormError message={error} />
            <div className="flex flex-wrap justify-end gap-2">
              <Button onClick={() => setConfirming(false)} disabled={pending}>
                {t("grammar.add.cancel")}
              </Button>
              <Button
                variant="primary"
                onClick={proposal ? confirmReject : confirmRemove}
                disabled={pending}
              >
                {t(proposal ? "grammar.add.reject" : "grammar.add.remove")}
              </Button>
            </div>
          </div>
        </Dialog>
      ) : null}
    </div>
  );
}
