import type { SpeakerColor } from "@/lib/bible/speakerColors";

export interface SpeakerNameProps {
  name: string;
  /** Colour of the dot; absent = no dot, when the text does not show the colour. */
  color?: SpeakerColor;
}

/** The name of a speaker in normal text colour, with the dot of the speaker's colour (roadmap 0041.4f). */
export function SpeakerName({ name, color }: SpeakerNameProps) {
  return (
    <span className="inline-flex items-center gap-2 whitespace-nowrap text-fg">
      {color && <span aria-hidden="true" className="speaker-dot" data-color={color} />}
      {name}
    </span>
  );
}
