# Carpe Diem

[![CI](https://github.com/dc905/carpe-diem/actions/workflows/ci.yml/badge.svg)](https://github.com/dc905/carpe-diem/actions/workflows/ci.yml)

A habit tracker with streaks and a Todoist-style to-do list. Built with C#, Blazor, EF Core and ASP.NET Core Identity. It runs in any browser and installs on your phone like an app.

![Today view](docs/screenshots/today.png)

## Features

**Habits**
- Flexible schedules: every day, every N days, specific weekdays (`Mon, Wed, Thu`), N times per week / month / year, or every N weeks / months
- Streaks that understand the schedule: rest days never break a Mon/Wed/Thu streak, and "3× per week" counts whole weeks
- Counted habits like "drink water 8×", with a progress ring that fills up during the day
- Current and best streak, completion rate, a 7-day strip, and a history heatmap where you can fill in a missed day
- Skip days for when you're sick or travelling: the streak is kept (it doesn't grow either)
- Insights: your strongest and weakest weekdays, a weekly trend, and a habit-by-weekday grid
- Reorder habits however you like

**Tasks**
- Natural-language quick add: `Submit lab tomorrow at 5pm p1 #school @urgent`
- Projects, labels, priorities (P1–P4), due dates and times, and nested sub-tasks
- Recurring tasks: `every mon wed`, `every 2 weeks`, `every month on the 1st`, `every! 3 days` (counted from when you finish)
- Today, Inbox, Upcoming (14 days), project, label, search and completed views

**Accounts**
- Sign in with email and password, Google, or Apple
- Every account's data is private, and every database query is filtered by the signed-in user
- Live sync: check a habit off on your phone and your laptop updates instantly
- Your own time zone, so your day and your streaks reset at your midnight
- Forgot-password emails, backup download and restore, and full account deletion

**Focus and distractions**
- Focus timer (15/25/50/90 min or custom) that can count as a check-in for a habit
- iPhone: starting a session runs a Shortcut that turns on a Focus mode, so iOS blocks the apps you choose
- Computer: a browser extension (Chrome, Edge, Brave, Arc) blocks YouTube, Instagram, TikTok… during focus sessions, and until the habits you pick are done for the day. You can check those habits in from the block page

**Staying on track**
- Push reminders on your phone and computer: per-habit reminder times, a heads-up before timed tasks, a morning brief and an evening check-in
- Daily mood and a one-line note, with mood trends on Stats
- Weekly review: completion, focus time, mood, your weakest habit and suggestions. With an Anthropic API key it's written by Claude (only totals and habit names are sent)
- Accountability partner: a private link that shows a friend the streaks you choose, nothing else

**Siri and friends**
- “Hey Siri, add to Carpe Diem…”, “Hey Siri, check in gym”, “Hey Siri, what's left today”: three Shortcuts (setup steps in Settings → Siri) that also work from the Action Button
- Habits that check themselves in: link a habit to your GitHub username and it's ticked on days you push code
- Friends: follow people through their share links and compete on a streak leaderboard

**Calendar and import**
- Up to 8 calendars (Google, Apple, Outlook, Moodle deadlines…) on Today and Upcoming, each in its own colour
- Your tasks in Google Calendar, Apple Calendar or Outlook, through a private subscription link
- One-click import of your Todoist projects and tasks (priorities, dates, repeats, labels, sub-tasks)

| Habit detail | Phone, light and dark | Sign in |
|---|---|---|
| ![Habit detail](docs/screenshots/habit-detail.png) | ![Phone](docs/screenshots/mobile.png) | ![Sign in](docs/screenshots/sign-in.png) |

![Insights](docs/screenshots/insights.png)

| Focus on iPhone | Weekly review | Shared streaks | Browser block page |
|---|---|---|---|
| ![Focus](docs/screenshots/focus.png) | ![Weekly review](docs/screenshots/weekly-review.png) | ![Share page](docs/screenshots/share.png) | ![Blocked](docs/screenshots/extension-blocked.png) |

## Run it locally

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/dc905/carpe-diem.git
cd carpe-diem
dotnet run --project src/CarpeDiem.Web
```

Open the URL it prints and create an account. With no database configured, the app uses a local SQLite file (`src/CarpeDiem.Web/data/carpe-diem.db`), so there's nothing to set up. To look around with demo content, go to **Settings → Load sample data**.

Run the tests with `dotnet test`.

## Put it online (and on your phone)

You need two free accounts: **Supabase** holds the database, and a host like **Render** runs the app.

### 1. Create the database on Supabase

1. Create a project at [supabase.com](https://supabase.com). Pick the region closest to you (for example *Canada (Central)*), and save the database password.
2. Click **Connect** at the top of the project and choose **Session pooler**. Copy the connection string; it looks like
   `postgresql://postgres.abcd:[YOUR-PASSWORD]@aws-0-ca-central-1.pooler.supabase.com:5432/postgres`.
   Use the *Session pooler* string, not the *Direct connection* one: the direct one only works over IPv6, which most hosts don't support.
3. Replace `[YOUR-PASSWORD]` with your database password.

You don't need to create any tables. The app creates them on first start.

### 2. Deploy the app on Render

1. At [render.com](https://render.com), choose **New → Web Service** and connect this GitHub repository. Render finds the `Dockerfile` by itself.
2. Pick a region near your Supabase region (e.g. *Ohio* or *Virginia* for Canada Central).
3. Add an environment variable `ConnectionStrings__Default` set to your Supabase connection string.
4. Deploy. When it's live, open the `onrender.com` link and create your account.

On Render's free plan, the app goes to sleep after 15 minutes without visitors, so the first visit after a break takes a little while to load. The paid plan keeps it awake. Any other Docker host (Railway, Fly.io, Azure App Service) works the same way: set `ConnectionStrings__Default` and deploy.

### 3. Add it to your phone

Open your site on your phone. On iPhone, tap **Share → Add to Home Screen**. On Android, tap **⋮ → Add to Home screen** (or **Install app**). It opens full-screen like a normal app.

### Optional: Google and Apple sign-in

The buttons only appear once their keys are set. Add these as environment variables on your host (locally, use `dotnet user-secrets` in `src/CarpeDiem.Web`).

**Google.** In the [Google Cloud Console](https://console.cloud.google.com/apis/credentials), create an *OAuth client ID* (type *Web application*) with the redirect URI `https://YOUR-SITE/signin-google`. Then set:

| Variable | Value |
|---|---|
| `Authentication__Google__ClientId` | The client ID |
| `Authentication__Google__ClientSecret` | The client secret |

**Apple** (requires a paid Apple Developer account). Create a *Services ID* with *Sign in with Apple* enabled and the return URL `https://YOUR-SITE/signin-apple`, and a *Sign in with Apple* key (`.p8` file). Then set:

| Variable | Value |
|---|---|
| `Authentication__Apple__ClientId` | The Services ID (e.g. `com.example.carpediem`) |
| `Authentication__Apple__TeamId` | Your team ID |
| `Authentication__Apple__KeyId` | The key's ID |
| `Authentication__Apple__PrivateKey` | The contents of the `.p8` file (`\n` for line breaks is fine) |

### Optional: password-reset emails

Create a free account at [resend.com](https://resend.com) and an API key, then set `Email__ResendApiKey`. To send from your own address, verify a domain in Resend and set `Email__From` (e.g. `Carpe Diem <hello@yourdomain.com>`). Without a domain, Resend's test sender only delivers to the email you signed up to Resend with. That's fine while it's just you. Without any key, reset links are written to the app's log instead.

### Optional: AI weekly review

Create a key at [console.anthropic.com](https://console.anthropic.com) and set `AI__AnthropicApiKey`. `AI__Model` picks the model (default `claude-haiku-5-5`, the cheapest; a review costs a fraction of a cent). Without a key, the review page shows rule-based suggestions instead.

### Reminders and the free Render plan

Reminders are sent by the server every minute. Render's free plan puts the app to sleep after 15 minutes without visitors, and a sleeping app sends nothing. Either use a paid instance, or point a free uptime monitor (e.g. [UptimeRobot](https://uptimerobot.com)) at `https://your-app.onrender.com/health` every 5 minutes.

On iPhone, push notifications only work once Carpe Diem is added to the Home Screen (iOS 16.4+). Then open **Settings → Notifications → Turn on for this device**. Set `Push__Subject` to `mailto:you@example.com` so push services can reach you if something goes wrong; the push keys are generated and stored in the database automatically.

### Set up blocking

- **iPhone:** in Settings → Focus, create a Focus that only allows the apps you need. In Shortcuts, make `Focus On` (Set Focus → On) and `Focus Off`. Type those names in Carpe Diem → Settings → Focus & blocking.
- **Computer:** in Settings → Focus & blocking, download the extension, unzip it, open `chrome://extensions`, turn on Developer mode, click **Load unpacked** and choose the folder. Create a key on the same page and paste it with your site's address into the extension's settings. Sites and unlock habits are edited in the app.

### Other settings

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Default` | *(empty: local SQLite)* | PostgreSQL connection string, in `postgresql://` or `Host=…` form |
| `CarpeDiem__DefaultTimeZone` | `America/Toronto` | Time zone for accounts that haven't picked one. New accounts use their browser's time zone automatically |
| `AI__AnthropicApiKey`, `AI__Model` | *(empty)*, `claude-haiku-5-5` | AI weekly review |
| `Push__Subject` | *(empty)* | Contact for push services, e.g. `mailto:you@example.com` |
| `Email__ResendApiKey`, `Email__From` | *(empty)* | Password-reset emails |
| `GitHub__Token` | *(empty)* | Optional GitHub token for automatic check-ins. Without one, GitHub allows 60 lookups an hour, plenty for a few dozen people |

## Quick-add cheat sheet

| Type | Examples |
|---|---|
| Dates | `today`, `tomorrow`, `fri`, `next monday`, `next week`, `in 3 days`, `dec 25`, `25th of december`, `2027-02-14` |
| Times | `5pm`, `at 17:30`, `8 pm`, `noon` |
| Priority | `p1` (urgent) to `p4` |
| Project / label | `#school`, `@urgent` (new projects are created automatically) |
| Repeat | `daily`, `every weekday`, `every tue fri`, `every other week`, `every 15th`, `every! 3 days` |
| Habit counts | `3x/week`, `3 times a week`, `twice a month`, `8x` |
| Literal text | Wrap it in quotes: `"Monday meeting notes" friday` |

Press <kbd>q</kbd> anywhere to jump to quick add.

## How it's built

```
src/
  CarpeDiem.Core   Models, scheduling engine, streak calculator, quick-add parser, shared rules (no dependencies)
  CarpeDiem.Data   EF Core + ASP.NET Core Identity: PostgreSQL in production, SQLite locally; migrations
  CarpeDiem.Web    Blazor Server UI, sign-in pages and endpoints
tests/
  CarpeDiem.Core.Tests   xUnit: scheduling, streaks, parsing, rules, and the data layer on a real SQLite database
```

### Design choices for speed

- **One recurrence engine.** A single `Recurrence` type powers both habit schedules and recurring tasks.
- **O(1) period lookup.** `HabitSchedule` turns any date into a numbered period with plain arithmetic, so a streak is simply a run of consecutive completed period numbers.
- **Streaks are cached on the habit.** They're recounted in one O(n) pass only when a check-in changes. They also stay correct as days pass without a recount, because the app only checks whether the last completed period is the current or the previous one.
- **One query per list.** The Today and Habits screens load every habit's status and last 7 days in a single query, using an index on `(UserId, Date)`. Task lists on the same page share one cached lookup of projects and sub-task counts, which is dropped as soon as anything changes.
- **Short-lived database contexts.** Each operation opens its own `DbContext` from a factory: the recommended Blazor Server pattern, and safe under quick double-taps.
- **Live updates without polling.** A change publishes the owner's id, and only that user's open sessions reload.

### Security

- Passwords are hashed by ASP.NET Core Identity, with lockout after repeated failures.
- Open sessions are re-checked every 30 minutes, so a password change signs out other devices.
- Sign-in redirects can only point inside the site.
- Sign-in, sign-up and password-reset pages allow 20 requests a minute per IP address.
- "Forgot password" gives the same answer whether or not an account exists, and reset links expire after 2 hours.
- Every data query is scoped to the signed-in user, and tests check that one account can't read or change another's data.
- Cookie-encryption keys are stored in the database, so redeploys don't sign everyone out.

### Database migrations

Migrations target PostgreSQL and live in `src/CarpeDiem.Data/Migrations`; the app applies them on startup. When the data model changes on a branch, the **Database migrations** GitHub Action generates the new migration and commits it, so you don't need the `dotnet-ef` tool installed. You can also run it by hand from the Actions tab.

## Roadmap

- [x] Password reset by email
- [x] Skip days that keep streaks alive
- [x] Habit reordering
- [x] Weekday insights
- [x] Reminders and push notifications
- [x] Focus sessions, app blocking (iPhone Focus) and site blocking (browser extension)
- [x] Calendar both ways, Todoist import
- [x] Mood journal, weekly review, accountability sharing
- [x] Siri and Action Button shortcuts, several calendars, GitHub check-ins, friends leaderboard, offline screen
- [ ] Native iPhone app (Screen Time API for real app blocking)
- [ ] Drag-and-drop ordering for tasks
