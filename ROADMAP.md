# Roadmap

Teta is a Things-style to-do app for Windows (WinUI 3, .NET 10, Portuguese UI).
Tasks live in `teta.json` in the app's local data folder.

## Done

- Inbox, Today (manhã / tarde / noite), Próximos, A qualquer altura, Algum dia, Registo, Lixo
- Lists with progress, checklists, `#tags`, deadlines, search, quick entry (`Ctrl+N`, `#tag`, `// nota`)

## 1. Reliability (in progress)

- [x] Quick entry: a URL such as `https://…` no longer starts the note
- [x] Save: failed writes are retried automatically; a failed final write no longer crashes on exit
- [x] Load: timestamped backup of an unreadable file; an unreadable (locked) file is never overwritten; `Version` field in the file for future migrations
- [x] Today / Próximos roll over at midnight without restarting the app
- [x] Typing in a title, note or tag box no longer rebuilds the whole list
- [x] Próximos keeps tasks completed today (like the other views); adding a list no longer closes the open card
- [x] NuGet packages pinned (no more `Version="*"`)
- [ ] Tell the user when the data file is read-only (`TodoStore.IsReadOnly`)
- [ ] Single-instance app (two copies would overwrite each other's file)
- [ ] Confirm "Esvaziar lixo" and "Eliminar lista"
- [ ] Quick entry from Registo / Lixo should land somewhere visible
- [ ] Tests (`PtDates`, quick-entry parsing, JSON round-trip) and a `windows-latest` CI build

## 2. Dates and reminders

- [ ] Deadline "em atraso" (overdue) styling
- [ ] Date picker for scheduling and deadlines in the open card
- [ ] Store scheduled dates as `DateOnly` (avoids DST / time-zone off-by-one)
- [ ] Reminders / toast notifications
- [ ] Recurring tasks

## 3. Organising

- [ ] Drag to reorder, drag onto a list
- [ ] Tag filter
- [ ] Headings inside lists

## 4. Data safety

- [ ] Export / import (JSON)
- [ ] Automatic rolling backups
- [ ] Optional sync
