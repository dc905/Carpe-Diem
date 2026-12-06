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

| Habit detail | Phone, light and dark | Sign in |
|---|---|---|
| ![Habit detail](docs/screenshots/habit-detail.png) | ![Phone](docs/screenshots/mobile.png) | ![Sign in](docs/screenshots/sign-in.png) |

![Insights](docs/screenshots/insights.png)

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

### Other settings

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Default` | *(empty: local SQLite)* | PostgreSQL connection string, in `postgresql://` or `Host=…` form |
| `CarpeDiem__DefaultTimeZone` | `America/Toronto` | Time zone for accounts that haven't picked one. New accounts use their browser's time zone automatically |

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
- [ ] Reminders and push notifications
- [ ] Drag-and-drop ordering for tasks
