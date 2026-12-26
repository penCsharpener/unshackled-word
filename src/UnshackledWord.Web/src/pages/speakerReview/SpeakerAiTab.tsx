import { SpeakerRunCard } from "./SpeakerRunCard";

/** "KI-Vorschläge" (roadmap 0041.8f): the run part. 0041.8g adds filters and the list beside the card. */
export function SpeakerAiTab() {
  return (
    <div className="flex flex-col gap-4">
      <SpeakerRunCard />
    </div>
  );
}
