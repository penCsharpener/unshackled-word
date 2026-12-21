# 0038 · Goal

A reader cannot record what they have read. The app stores notes and vocabulary progress per user, but nothing about reading, so anyone working through the Bible keeps a list elsewhere.

Chapter ticks would be too coarse: 142 of the 1189 Elb1871 chapters have more than 40 verses, and Psalm 119 has 176. Readers stop in the middle of such chapters.

## End state

- A signed-in reader ticks single verses, ranges or everything up to a verse in the reader, and sees where to continue.
- Progress belongs to a named read-through ("Lesedurchgang"). Starting a new one keeps the old one.
- An overview page shows every book and chapter of a read-through and lets the reader catch up on chapters read elsewhere.
- An optional floating button offers the same actions one-handed, with a donut ring on long press.
- Everything the floating button does is also possible without it.

## Out of scope

- Reading plans with dates or daily portions, reminders, streaks and statistics over time. `ReadAt` is stored, so statistics can be added later.
- Read-throughs limited to selected books.
- Automatic marking by scrolling or time on screen: it would record verses nobody read.
- Progress for anonymous readers, sharing progress, and any admin view of it.
- Chapter fill in the header's `BibleChapterPicker`.
- Tracking per translation or literalness level: a verse is read, whichever level was shown.
