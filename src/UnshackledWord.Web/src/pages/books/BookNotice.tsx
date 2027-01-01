import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";

/** A book page without its book: loading, unknown, failed or not allowed; with the way back to the library. */
export function BookNotice({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col items-start gap-4 md:p-4">
      {children}
      <Link to="/books?tab=library" className="text-accent underline">
        ← {t("library.back")}
      </Link>
    </section>
  );
}
