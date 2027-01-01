import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { formatNumber } from "@/lib/chart";
import type {
  MyBooksImportDropped,
  MyBooksImportResult,
  MyBooksPart,
} from "@/lib/library/myBooksFile";
import { PagedList } from "./PagedList";

const PARTS: MyBooksPart[] = ["book", "reading", "goal", "note"];
/** Reasons that mean "this is here already". */
const HERE = ["readingExists", "goalExists", "noteExists", "noteDiffers"];
const REASONS = [...HERE, "secondOpenReading", "goalWithoutBooks"];
/** What the server can find wrong with a book, as in the library import. */
const BOOK_FIELDS = [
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
const FIELDS: Record<MyBooksPart, string[]> = {
  book: ["key"],
  reading: ["format", "book", "key", "pages", "state", "closedOn"],
  goal: ["format", "name", "dueDate", "state", "books", "duplicateBook"],
  note: ["format", "book", "noteId", "page", "toPage", "line", "body", "tooManyNotes"],
};

const added = (result: MyBooksImportResult) =>
  result.addedBooks + result.addedReadings + result.addedGoals + result.addedNotes;

/** Whether the file would add anything at all. */
export const addsSomething = (result: MyBooksImportResult) => added(result) > 0;

export function previewHeading(t: TFunction, result: MyBooksImportResult): string {
  if (addsSomething(result)) return t("myBooksFile.comes");
  if (result.dropped.length === 0) return t("myBooksFile.nothingInFile");
  return t(
    result.dropped.every(({ reason }) => HERE.includes(reason))
      ? "myBooksFile.allHere"
      : "myBooksFile.nothingAdded",
  );
}

function sentence(t: TFunction, { part, reason, field }: MyBooksImportDropped): string {
  if (REASONS.includes(reason)) return t(`myBooksFile.reason.${reason}`);
  if (reason === "bookInvalid") {
    const wrong = t(
      `libraryFile.invalid.${field && BOOK_FIELDS.includes(field) ? field : "other"}`,
    );
    return `${t(`myBooksFile.bookInvalid.${part}`)} ${wrong}`;
  }
  return field && FIELDS[part]?.includes(field)
    ? t(`myBooksFile.invalid.${part}.${field}`)
    : t("libraryFile.invalid.other");
}

function name(t: TFunction, { part, title, position }: MyBooksImportDropped): string {
  if (part === "note") {
    return title
      ? t("myBooksFile.note", { title, position })
      : t("myBooksFile.noteUntitled", { position });
  }
  if (title) return title;
  return part === "goal"
    ? t("myBooksFile.goalUntitled", { position })
    : t("libraryFile.untitled", { position });
}

/** Preview and result of the import of the own data. */
export function MyBooksReport({ result, done }: { result: MyBooksImportResult; done: boolean }) {
  const { t, i18n } = useTranslation();
  const counts = [
    ["books", result.addedBooks],
    ["readings", result.addedReadings],
    ["goals", result.addedGoals],
    ["notes", result.addedNotes],
  ] as const;
  return (
    <>
      <ul className="flex flex-wrap gap-x-6 gap-y-2">
        {counts.map(([key, count]) => (
          <li key={key} className="flex items-baseline gap-2">
            <span className="text-2xl font-semibold">{formatNumber(count, i18n.language)}</span>{" "}
            <span>{t(`myBooksFile.sum.${key}`, { count })}</span>
          </li>
        ))}
      </ul>
      <PagedList
        label={t("myBooksFile.newInLibrary")}
        items={result.titles}
        row={(title, index) => ({
          key: String(index),
          content: <span className="break-words">{title}</span>,
        })}
      />
      {!done && result.addedBooks > 0 && (
        <p className="rounded-md border border-border p-3 text-sm">
          {t("myBooksFile.visible", { count: result.addedBooks })}
        </p>
      )}
      {PARTS.map((part) => (
        <PagedList
          key={part}
          defaultOpen
          label={t(done ? "myBooksFile.dropped" : "myBooksFile.drops", {
            part: t(`myBooksFile.part.${part}`),
          })}
          items={result.dropped.filter((item) => item.part === part)}
          row={(item) => ({
            key: `${item.position}-${item.reason}`,
            content: (
              <span className="flex flex-col py-1 break-words">
                <span className="font-medium text-fg">{name(t, item)}</span>
                <span>{sentence(t, item)}</span>
              </span>
            ),
          })}
        />
      ))}
      {result.skippedEntries > 0 && (
        <p className="text-sm text-fg-muted">
          {t("myBooksFile.skippedEntries", { count: result.skippedEntries })}
        </p>
      )}
      {result.incompleteGoals.map((goal) => (
        <p key={goal.position} className="text-sm break-words text-fg-muted">
          {t("myBooksFile.incompleteGoal", { name: goal.name, count: goal.missing })}
        </p>
      ))}
    </>
  );
}
