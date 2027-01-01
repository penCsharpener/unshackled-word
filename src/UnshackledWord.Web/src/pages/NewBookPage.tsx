import { useTranslation } from "react-i18next";
import { Navigate, useNavigate } from "react-router";
import { useAuth } from "@/lib/auth/AuthContext";
import { BookForm } from "./books/BookForm";

/** `/books/new`: every signed-in user adds books to the shared library (roadmap 0047). */
export function NewBookPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const navigate = useNavigate();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <h1 className="text-2xl font-semibold">{t("library.newTitle")}</h1>
      <p className="text-fg-muted">{t("library.intro")}</p>
      <BookForm
        onSaved={(book) => navigate(`/books/${book.id}`, { replace: true })}
        onCancel={() => navigate("/books?tab=library")}
      />
    </section>
  );
}
