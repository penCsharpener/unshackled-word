import { SpeakerAiList } from "./SpeakerAiList";
import { SpeakerRunCard } from "./SpeakerRunCard";

/**
 * "KI-Vorschläge" (roadmap 0041.8f/g): the run and, beside it, never inside it (the card polls), the answers to
 * review. The filters of the list are in the URL.
 */
export function SpeakerAiTab() {
  return (
    <div className="flex flex-col gap-4">
      <SpeakerRunCard />
      <SpeakerAiList />
    </div>
  );
}
