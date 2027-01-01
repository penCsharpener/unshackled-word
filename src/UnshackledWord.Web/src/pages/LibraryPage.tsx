import { useTranslation } from "react-i18next";
import { Link, Navigate } from "react-router";
import { buttonClasses } from "@/components/Button";
import { useAuth } from "@/lib/auth/AuthContext";
import { LibraryTab } from "./books/LibraryTab";

/**
 * `/books`: the shared library (roadmap 0047). It is the only tab so far, so there is no tab bar; "Meine Bücher" and
 * "Studienziele" join it as siblings of `LibraryTab`, chosen by `?tab=`.
 */
export function LibraryPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">{t("library.heading")}</h1>
        <Link to="/books/new" className={buttonClasses({ variant: "primary" })}>
          {t("library.add")}
        </Link>
      </div>
      <LibraryTab />
    </section>
  );
}
