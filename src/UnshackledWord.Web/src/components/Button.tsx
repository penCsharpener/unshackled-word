import type { ButtonHTMLAttributes, Ref } from "react";

const variants = {
  primary: "bg-accent text-accent-fg hover:opacity-90",
  secondary:
    "border border-border bg-surface text-fg hover:bg-surface-muted aria-pressed:border-accent aria-pressed:bg-mark-same",
  ghost: "text-fg hover:bg-surface-muted",
  inline: "",
  chip: "",
} as const;

const sizes = {
  sm: "px-2 py-1 text-sm",
  md: "px-4 py-2 text-base",
} as const;

const INLINE_CLASSES = "cursor-pointer rounded-sm px-0.5 transition-colors";
/** Pill for a reference chip (syntax panel): solid for a head, dashed and transparent for `data-kind="referent"` / `"subject"`. */
const CHIP_CLASSES =
  "chip-button inline-flex cursor-pointer items-baseline gap-1 whitespace-nowrap rounded-full border border-border bg-surface-muted px-2 text-xs leading-relaxed transition-colors hover:border-accent";

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: keyof typeof variants;
  size?: keyof typeof sizes;
  ref?: Ref<HTMLButtonElement>;
}

export type ButtonStyle = Pick<ButtonProps, "variant" | "size">;

/** Class string of a Button, for elements that must look like one (e.g. router links). */
export function buttonClasses({ variant = "secondary", size = "md" }: ButtonStyle = {}): string {
  // Text-flow buttons (scripture words) keep the font, size and line-height of the surrounding text.
  if (variant === "inline") return INLINE_CLASSES;
  if (variant === "chip") return CHIP_CLASSES;
  return `inline-flex items-center justify-center gap-2 rounded-md font-medium transition-colors disabled:cursor-not-allowed disabled:opacity-50 ${variants[variant]} ${sizes[size]}`;
}

export function Button({
  variant = "secondary",
  size = "md",
  type = "button",
  className = "",
  ...props
}: ButtonProps) {
  return (
    // biome-ignore lint/plugin: this is the one place the native button is wrapped
    <button type={type} className={`${buttonClasses({ variant, size })} ${className}`} {...props} />
  );
}
