import { useQueryClient } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { describeApiError } from "@/lib/api";
import { formatNumber } from "@/lib/chart";
import { libraryProblem } from "@/lib/library/api";
import {
  LIBRARY_FILE_MAX_BYTES,
  type LibraryImportDropped,
  type LibraryImportResult,
  libraryFileApi,
} from "@/lib/library/file";
import { refreshLibrary } from "@/lib/library/refresh";
import { ExportCard } from "../transfer/ExportCard";
import { ImportCard } from "../transfer/ImportCard";
import { PagedList } from "../transfer/PagedList";

const FILE_CODES = ["fileTooLarge", "fileFormat", "fileVersion", "tooManyBooks"];
/** The library has grown beyond what one file may hold. */
const EXPORT_CODES = ["fileTooLarge", "tooManyBooks"];
const FIELDS = [
  "format",
  "title",
  "subtitle",
  "authors",
  "duplicateAuthor",
  "lastName",
  "firstName",
  "note",
  "name",
  "place",
  "pages",
  "year",
  "edition",
  "description",
  "tooManyIsbns",
  "isbnFormat",
  "isbnCheckDigit",
];
const REASONS = ["isbnExists", "sameBook", "twiceInFile"];

function reason(t: TFunction, { reason, field }: LibraryImportDropped): string {
  if (REASONS.includes(reason)) return t(`libraryFile.reason.${reason}`);
  return t(`libraryFile.invalid.${field && FIELDS.includes(field) ? field : "other"}`);
}

function heading(t: TFunction, { addedBooks, dropped }: LibraryImportResult): string {
  if (addedBooks === 0) {
    if (dropped.length === 0) return t("libraryFile.noBooks");
    return t(
      dropped.some((book) => book.reason === "invalid")
        ? "libraryFile.nothingAdded"
        : "libraryFile.allHere",
    );
  }
  const added = t("libraryFile.comes", { count: addedBooks });
  return dropped.length === 0
    ? added
    : `${added}, ${t("libraryFile.falls", { count: dropped.length })}`;
}

function Report({ result, done }: { result: LibraryImportResult; done: boolean }) {
  const { t, i18n } = useTranslation();
  const counts = [
    ["books", result.addedBooks],
    ["authors", result.addedAuthors],
    ["publishers", result.addedPublishers],
  ] as const;
  return (
    <>
      <ul className="flex flex-wrap gap-x-6 gap-y-2">
        {counts.map(([key, count]) => (
          <li key={key} className="flex items-baseline gap-2">
            <span className="text-2xl font-semibold">{formatNumber(count, i18n.language)}</span>{" "}
            <span>{t(`libraryFile.sum.${key}`, { count })}</span>
          </li>
        ))}
      </ul>
      <PagedList
        label={t("libraryFile.newBooks")}
        items={result.titles}
        row={(title, index) => ({ key: String(index), content: title })}
      />
      <PagedList
        defaultOpen
        label={t(done ? "libraryFile.dropped" : "libraryFile.drops")}
        items={result.dropped}
        row={(book) => ({
          key: String(book.position),
          content: (
            <span className="flex flex-col py-1">
              <span className="font-medium text-fg">
                {book.title || t("libraryFile.untitled", { position: book.position })}
              </span>
              <span>{reason(t, book)}</span>
              {book.bookId !== undefined && (
                // a new tab: the chosen file and its preview stay
                <Link
                  to={`/books/${book.bookId}`}
                  target="_blank"
                  className="inline-flex items-center self-start text-accent underline pointer-coarse:min-h-11"
                >
                  {t("library.toBook")}
                </Link>
              )}
            </span>
          ),
        })}
      />
    </>
  );
}

/** The tab "Übertragen" of `/edit/library` (roadmap 0047.15f, 0047.16f), for admins. */
export function LibraryTransfer() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-muted">{t("libraryFile.adminsOnly")}</p>
      <ExportCard
        intro={t("libraryFile.exportIntro")}
        hint={t("libraryFile.exportHint")}
        action={t("libraryFile.download")}
        download={libraryFileApi.export}
        errorText={(error) => {
          const code = libraryProblem(error)?.code;
          return code && EXPORT_CODES.includes(code)
            ? t(`libraryFile.exportError.${code}`)
            : undefined;
        }}
      />
      <ImportCard<LibraryImportResult>
        intro={t("libraryFile.importIntro")}
        fileLabel={t("libraryFile.file")}
        maxBytes={LIBRARY_FILE_MAX_BYTES}
        send={libraryFileApi.import}
        errorText={(error, step) => {
          const code = libraryProblem(error)?.code;
          if (code && FILE_CODES.includes(code)) return t(`libraryFile.error.${code}`);
          return describeApiError(error, t(`libraryFile.error.${step}`));
        }}
        heading={(preview) => heading(t, preview)}
        action={({ addedBooks }) =>
          addedBooks > 0 ? t("libraryFile.start", { count: addedBooks }) : null
        }
        report={(result, done) => <Report result={result} done={done} />}
        finish={{ to: "/edit/library", label: t("libraryFile.finish") }}
        onWritten={() => refreshLibrary(queryClient)}
      />
    </div>
  );
}
