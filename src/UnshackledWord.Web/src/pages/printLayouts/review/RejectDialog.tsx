import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { TextField } from "@/components/TextField";
import { REASON_MAX_LENGTH } from "@/lib/printLayouts/review";

/** Asks for the reason; mounted per rejection, so typing renders only the dialog. */
export function RejectDialog({
  edition,
  busy,
  onCancel,
  onReject,
}: {
  edition: boolean;
  busy: boolean;
  onCancel: () => void;
  onReject: (reason: string | undefined) => void;
}) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  return (
    <Dialog
      open
      onClose={onCancel}
      dismissible={!busy}
      title={t("printReview.rejectTitle")}
      footer={
        <>
          <Button onClick={onCancel} disabled={busy}>
            {t("printReview.cancel")}
          </Button>
          <Button
            variant="primary"
            disabled={busy}
            onClick={() => onReject(reason.trim() || undefined)}
          >
            {t("printReview.reject")}
          </Button>
        </>
      }
    >
      <div className="grid gap-2">
        {edition && <p>{t("printReview.rejectEditionText")}</p>}
        <TextField
          label={t("printReview.reasonLabel")}
          value={reason}
          required={false}
          maxLength={REASON_MAX_LENGTH}
          onChange={(value) => setReason(value.slice(0, REASON_MAX_LENGTH))}
          multiline
          rows={3}
        />
        <p className="text-end text-xs text-fg-muted">
          {t("printReview.counter", { length: reason.length, max: REASON_MAX_LENGTH })}
        </p>
      </div>
    </Dialog>
  );
}
