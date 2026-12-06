# Carpe Diem

[![CI](https://github.com/dc905/carpe-diem/actions/workflows/ci.yml/badge.svg)](https://github.com/dc905/carpe-diem/actions/workflows/ci.yml)

A habit tracker with streaks and a Todoist-style to-do list, built with C# and Blazor.

![Today view](docs/screenshots/today.png)

## Features

**Habits**
- Flexible schedules: every day, every N days, specific weekdays (`Mon, Wed, Thu`), N times per week / month / year, or every N weeks / months
- Streaks that understand the schedule: rest days never break a Mon/Wed/Thu streak, and "3× per week" counts whole weeks
- Counted habits like "drink water 8×", with a progress ring that fills up during the day
- Current and best streak, completion rate, a 7-day strip, and a GitHub-style history heatmap where you can backfill a missed day
- Archive habits without losing their history

**Tasks**
- Natural-language quick add: `Submit lab tomorrow at 5pm p1 #school @urgent`
- Projects, labels, priorities (P1–P4), due dates and times, and nested sub-tasks
- Recurring tasks: `every mon wed`, `every 2 weeks`, `every month on the 1st`, `every! 3 days` (counted from when you finish it)
- Today, Inbox, Upcoming (next 14 days), project, label, search and completed views

**Everywhere**
- One live-updating screen: checking something off updates every count and open view
- Light and dark themes, a phone-friendly layout, and it can be installed as a PWA
- Press <kbd>q</kbd> to jump to quick add
- One-click JSON backup and restore

| Habit detail | Task editor | Mobile, dark |
|---|---|---|
| ![Habit detail](docs/screenshots/habit-detail.png) | ![Task editor](docs/screenshots/task-editor.png) | ![Mobile dark mode](docs/screenshots/mobile-dark.png) |

## Quick add cheat sheet

| Type | Examples |
|---|---|
| Dates | `today`, `tomorrow`, `fri`, `next monday`, `next week`, `in 3 days`, `dec 25`, `25th of december`, `2027-02-14` |
| Times | `5pm`, `at 17:30`, `8 pm`, `noon` |
| Priority | `p1` (urgent) to `p4` |
| Project / label | `#school`, `@urgent` (new projects are created automatically) |
| Repeat | `daily`, `every weekday`, `every tue fri`, `every other week`, `every 15th`, `every! 3 days` |
| Habit counts | `3x/week`, `3 times a week`, `twice a month`, `8x` |
| Literal text | Wrap it in quotes: `"Monday meeting notes" friday` |

## How it's built

```
src/
  CarpeDiem.Core   Domain models, scheduling engine, streak calculator, quick-add parser (no dependencies)
  CarpeDiem.Data   In-memory store with JSON snapshots, habit and task services
  CarpeDiem.Web    Blazor Server UI
tests/
  CarpeDiem.Core.Tests   xUnit tests for scheduling, streaks, parsing, services and persistence
```

### Design choices for speed

- **One recurrence engine.** A single `Recurrence` type powers both habit schedules and recurring tasks.
- **O(1) period lookup.** `HabitSchedule` turns any date into a numbered period (day, scheduled weekday, week block, month…) with plain arithmetic, so a streak is simply a run of consecutive completed period numbers.
- **O(n) streaks, computed only on change.** Streaks are calculated in one pass over a habit's check-ins, and only when a check-in changes. The result is cached on the habit.
- **O(1) reads for lists.** The cached streak stays correct as days go by, because the app only has to check whether the last completed period is the current or previous one. List views never load history.
- **Memory first, disk second.** A personal tracker holds a few thousand records, so the whole dataset lives in indexed dictionaries and every read is a memory lookup. Writes are debounced: five quick taps become one disk write. Each save goes to a temp file and is atomically moved into place, so a crash can't corrupt your data.
- **Swappable storage.** The UI only talks to `IHabitService` / `ITaskService`, so SQLite or a cloud backend can replace the JSON store without touching the pages.

## Running it

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/dc905/carpe-diem.git
cd carpe-diem
dotnet run --project src/CarpeDiem.Web
```

Then open the URL it prints (usually http://localhost:5000). To look around with demo content, go to **Settings → Load sample data**.

Run the tests with:

```bash
dotnet test
```

### Configuration

In `src/CarpeDiem.Web/appsettings.json`:

| Setting | Default | Meaning |
|---|---|---|
| `CarpeDiem:DataPath` | `data/carpe-diem.json` | Where your data is saved (relative to the web project) |
| `CarpeDiem:TimeZone` | `America/Toronto` | Your time zone. A new day, and a new streak period, starts at midnight here |

> **Note:** there's no login yet. The app is meant to run on your own computer. Don't expose it to the internet until authentication is added.

## Roadmap

- [ ] Sign-in, so it can be hosted and used from a phone anywhere
- [ ] SQLite storage option (EF Core)
- [ ] Reminders and notifications
- [ ] Drag-and-drop ordering for tasks and habits
- [ ] Streak freezes / skip days
