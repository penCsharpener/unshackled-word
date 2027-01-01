import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link, Navigate } from "react-router";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { bookNoteKeys, bookNotesApi } from "@/lib/bookNotes/api";
import { libraryProblem } from "@/lib/library/api";
import {
  MY_BOOKS_FILE_MAX_BYTES,
  type MyBooksImportResult,
  myBooksFileApi,
} from "@/lib/library/myBooksFile";
import { refreshLibrary } from "@/lib/library/refresh";
import { readingKeys, readingsApi, refreshReadings } from "@/lib/readings/api";
import { ExportCard } from "./transfer/ExportCard";
import { ImportCard } from "./transfer/ImportCard";
import { addsSomething, MyBooksReport, previewHeading } from "./transfer/MyBooksReport";

const EXPORT_CODES = [
  "tooManyBooks",
  "tooManyReadings",
  "tooManyEntries",
  "tooManyGoals",
  "tooManyNotes",
  "fileTooLarge",
];
const IMPORT_CODES = [...EXPORT_CODES, "fileFormat", "fileVersion", "tooManyNewBooks"];

/** `/books/transfer`: export and import of the own readings, study goals and notes (roadmap 0047.17f, 0047.18f). */
export function BooksTransferPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <title>{t("myBooksFile.title")}</title>
      <Link
        to="/books"
        className="self-start text-accent underline pointer-coarse:-my-2.5 pointer-coarse:py-2.5"
      >
        ← {t("bookReading.mine")}
      </Link>
      <div>
        <h1 className="text-2xl font-semibold">{t("myBooksFile.title")}</h1>
        <p className="text-fg-muted">{t("myBooksFile.lead")}</p>
      </div>
      <Transfer />
    </section>
  );
}

function Transfer() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const queryClient = useQueryClient();
  // what the file would hold: a book with a reading or a note
  const readings = useQuery({
    queryKey: readingKeys.list(user?.userId),
    queryFn: ({ signal }) => readingsApi.list(signal),
    staleTime: 0,
  });
  const noted = useQuery({
    queryKey: bookNoteKeys.books(user?.userId),
    queryFn: ({ signal }) => bookNotesApi.books(signal),
    staleTime: 0,
  });
  const empty = readings.data?.length === 0 && noted.data?.length === 0;
  return (
    <>
      <ExportCard
        intro={t("myBooksFile.exportIntro")}
        hint={t("myBooksFile.exportHint")}
        action={t("myBooksFile.download")}
        empty={empty ? t("myBooksFile.nothingToExport") : undefined}
        disabled={readings.isPending || noted.isPending}
        download={myBooksFileApi.export}
        errorText={(error) => {
          const code = libraryProblem(error)?.code;
          return code && EXPORT_CODES.includes(code)
            ? t(`myBooksFile.exportError.${code}`)
            : undefined;
        }}
      />
      <ImportCard<MyBooksImportResult>
        intro={t("myBooksFile.importIntro")}
        fileLabel={t("myBooksFile.file")}
        maxBytes={MY_BOOKS_FILE_MAX_BYTES}
        send={myBooksFileApi.import}
        errorText={(error, step) => {
          const code = libraryProblem(error)?.code;
          if (code && IMPORT_CODES.includes(code)) return t(`myBooksFile.error.${code}`);
          return describeApiError(error, t(`myBooksFile.error.${step}`));
        }}
        heading={(preview) => previewHeading(t, preview)}
        action={(preview) => (addsSomething(preview) ? t("myBooksFile.start") : null)}
        report={(result, done) => <MyBooksReport result={result} done={done} />}
        finish={{ to: "/books", label: t("myBooksFile.finish") }}
        onWritten={() => {
          refreshReadings(queryClient);
          refreshLibrary(queryClient);
        }}
      />
    </>
  );
}
