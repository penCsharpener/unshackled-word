import type { TFunction } from "i18next";
import { type CodeField, codeFields, parseCode } from "./additionCode";
import { paradigmLabel } from "./paradigm";

/** "Präsens Indikativ Aktiv, 1. Pl." / "Qal Perfekt (Qatal), 3. Sg. m"; null for a code that does not parse. */
export function codeLabel(t: TFunction, code: string, hebrew: boolean): string | null {
  const parts = parseCode(code, hebrew);
  if (!parts) return null;
  const key = (field: CodeField) => `${field.kind}.${field.values[parts[field.name] ?? ""]}`;
  const fields = codeFields(parts, hebrew);
  const by = (name: string) => fields.find((field) => field.name === name);
  const word = (name: string, short = false) => {
    const field = by(name);
    return field ? paradigmLabel(t, key(field), short) : "";
  };
  if (hebrew) {
    const form = word("form");
    const pgn = `${parts.person ?? ""}${parts.gender ?? ""}${parts.number ?? ""}`;
    const tail = pgn ? paradigmLabel(t, `pgn.${pgn}`) : "";
    return [[word("stem"), form].join(" "), tail].filter(Boolean).join(", ");
  }
  const head = [word("tense"), word("mood"), word("voice")].join(" ");
  const tail = [
    word("case", true),
    word("person", true),
    word("number", true),
    word("gender", true),
  ]
    .filter(Boolean)
    .join(" ");
  return [head, tail].filter(Boolean).join(", ");
}
