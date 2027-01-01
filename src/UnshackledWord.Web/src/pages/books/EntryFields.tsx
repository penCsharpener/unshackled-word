import { useTranslation } from "react-i18next";
import { TextField } from "@/components/TextField";
import { LIBRARY_LIMITS } from "@/lib/library/types";

/** What is typed for an author (`name` is the last name, `second` the first) or a publisher (`second` is the place). */
export interface EntryValues {
  name: string;
  second: string;
  note: string;
}

/** The field a refusal of the server stands at. */
export const FIELD_CODES: Record<string, keyof EntryValues> = {
  lastName: "name",
  firstName: "second",
  note: "note",
  name: "name",
  place: "second",
};

const optional = (text: string) => text.trim() || undefined;

export const authorValues = (values: EntryValues) => ({
  lastName: values.name.trim(),
  firstName: optional(values.second),
  note: optional(values.note),
});

export const publisherValues = (values: EntryValues) => ({
  name: values.name.trim(),
  place: optional(values.second),
});

export interface EntryFieldsProps {
  values: EntryValues;
  set: (key: keyof EntryValues, value: string) => void;
  /** The refused field. */
  invalid: keyof EntryValues | null;
  /** See `TextField`. */
  touch?: boolean;
}

/** The fields of an author, shared by the small create form and the correction of the maintainers. */
export function AuthorFields({ values, set, invalid, touch }: EntryFieldsProps) {
  const { t } = useTranslation();
  return (
    <>
      <div className="grid gap-3 sm:grid-cols-2">
        <TextField
          required={false}
          size="sm"
          touch={touch}
          label={t("library.author.lastName")}
          value={values.name}
          maxLength={LIBRARY_LIMITS.personNameLength}
          invalid={invalid === "name"}
          onChange={(value) => set("name", value)}
        />
        <TextField
          required={false}
          size="sm"
          touch={touch}
          label={t("library.author.firstName")}
          value={values.second}
          maxLength={LIBRARY_LIMITS.personNameLength}
          invalid={invalid === "second"}
          onChange={(value) => set("second", value)}
        />
      </div>
      <div className="flex flex-col gap-1">
        <TextField
          required={false}
          size="sm"
          touch={touch}
          label={t("library.author.note")}
          placeholder={t("library.author.noteExample")}
          value={values.note}
          maxLength={LIBRARY_LIMITS.noteLength}
          invalid={invalid === "note"}
          onChange={(value) => set("note", value)}
        />
        <p className="text-sm text-fg-muted">{t("library.author.noteHelp")}</p>
      </div>
    </>
  );
}

export function PublisherFields({ values, set, invalid, touch }: EntryFieldsProps) {
  const { t } = useTranslation();
  return (
    <div className="grid gap-3 sm:grid-cols-2">
      <TextField
        required={false}
        size="sm"
        touch={touch}
        label={t("library.publisher.name")}
        value={values.name}
        maxLength={LIBRARY_LIMITS.publisherNameLength}
        invalid={invalid === "name"}
        onChange={(value) => set("name", value)}
      />
      <TextField
        required={false}
        size="sm"
        touch={touch}
        label={t("library.publisher.place")}
        value={values.second}
        maxLength={LIBRARY_LIMITS.placeLength}
        invalid={invalid === "second"}
        onChange={(value) => set("second", value)}
      />
    </div>
  );
}
