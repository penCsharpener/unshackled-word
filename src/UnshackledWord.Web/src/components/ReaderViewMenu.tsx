import { useTranslation } from "react-i18next";
import { setReaderView, useReaderView } from "@/lib/bible/readerView";
import { HeaderMenu } from "./HeaderMenu";

const VIEWS = ["flow", "book"] as const;

/** Header menu "Aa" of the reader view: running text or book. Reads and stores `uw.reader.view` itself. */
export function ReaderViewMenu() {
  const { t } = useTranslation();
  const view = useReaderView();
  return (
    <HeaderMenu
      label={t("bible.view.menu")}
      triggerClassName="shrink-0 whitespace-nowrap font-semibold max-md:px-1!"
      trigger="Aa"
      items={VIEWS.map((key) => ({
        key,
        label: t(`bible.view.${key}`),
        role: "menuitemradio" as const,
        checked: view === key,
        onSelect: () => setReaderView(key),
      }))}
    />
  );
}
