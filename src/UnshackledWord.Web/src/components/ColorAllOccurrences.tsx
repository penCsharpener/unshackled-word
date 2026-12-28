import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useAuth } from "@/lib/auth/AuthContext";
import { normalizeStrongsKey } from "@/lib/composition/review";
import { Button } from "./Button";
import { ColorRuleDialog } from "./ColorRuleDialog";

/** "Alle Vorkommen färben" (roadmap 0044.8g): a new rule with one Strong's number filled in; for signed-in users. */
export const ColorAllOccurrences = memo(function ColorAllOccurrences({
  strongs,
}: {
  strongs: string;
}) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [open, setOpen] = useState(false);
  if (!user) return null;
  return (
    <div className="mt-2">
      <Button size="sm" onClick={() => setOpen(true)}>
        {t("bible.colorTags.allOccurrences")}
      </Button>
      {open && (
        <ColorRuleDialog
          strongs={normalizeStrongsKey(strongs) ?? strongs}
          onClose={() => setOpen(false)}
        />
      )}
    </div>
  );
});
