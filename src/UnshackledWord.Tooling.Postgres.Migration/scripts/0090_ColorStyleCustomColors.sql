-- A colour of a mark may be a user's own, #rrggbb, besides the ten of the palette (ColorNames.IsColor).
ALTER TABLE "unshackled-word"."ColorStyles"
    DROP CONSTRAINT IF EXISTS "ColorStyles_Background_CK",
    ADD CONSTRAINT "ColorStyles_Background_CK" CHECK ("Background" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Background" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_Brackets_CK",
    ADD CONSTRAINT "ColorStyles_Brackets_CK" CHECK ("Brackets" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Brackets" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_Quotes_CK",
    ADD CONSTRAINT "ColorStyles_Quotes_CK" CHECK ("Quotes" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Quotes" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_Underline_CK",
    ADD CONSTRAINT "ColorStyles_Underline_CK" CHECK ("Underline" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Underline" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_DottedUnderline_CK",
    ADD CONSTRAINT "ColorStyles_DottedUnderline_CK" CHECK ("DottedUnderline" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "DottedUnderline" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_Box_CK",
    ADD CONSTRAINT "ColorStyles_Box_CK" CHECK ("Box" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Box" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_Circle_CK",
    ADD CONSTRAINT "ColorStyles_Circle_CK" CHECK ("Circle" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "Circle" ~ '^#[0-9a-f]{6}$'),
    DROP CONSTRAINT IF EXISTS "ColorStyles_MarginLine_CK",
    ADD CONSTRAINT "ColorStyles_MarginLine_CK" CHECK ("MarginLine" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey') OR "MarginLine" ~ '^#[0-9a-f]{6}$');
