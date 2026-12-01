# Seventh Haven

A cross-faith prayer and support app. People join topical communities, share what they're
carrying, and others respond with a small set of preset responses. Authors post updates so
the people who responded hear how it turned out, and admins keep the space safe.

The name comes from its seven communities, the seven havens, with a nod to "seventh heaven".
The short form is 7Haven. (The code, projects and repository keep the working name
`PrayerApp`.)

![The Seventh Haven landing page in dark mode: "Seven havens. One for whatever you're carrying." beside seven numbered green pillars rising like a staircase](docs/screenshots/landing.jpg)

**Stack:** ASP.NET Core 10 minimal APIs · Blazor WebAssembly · EF Core · SQL Server 2025 ·
ASP.NET Core Identity + JWT · xUnit + Testcontainers · GitHub Actions

## What it does

- **Seven havens.** Seven topical communities, shown on the home page as seven numbered
  steps that rise to the seventh. The ones you've joined are green; the rest are clear
  glass.
- **A ranked feed.** Each community's feed balances recency, the last 24 hours of support,
  and urgency, and pages through with Load more.
- **Posts with a photo and a link.** Optional anonymity, an urgent flag that stands out
  gently for 48 hours, one photo, and one https link (a fundraiser or Cash App) labeled by
  platform with its real domain shown.
- **Responses that fit the moment.** Support responses for hard times, celebration
  responses for gratitude and answered prayers. Change or withdraw yours at any time.
  Authors see how many people responded and how, never who.
- **Updates.** Authors add follow-ups ("Out of surgery, it went well"), and everyone who
  responded is notified.
- **Live notifications** grouped per post behind a bell whose unread count updates the
  moment someone responds, over SignalR.
- **Reporting and moderation.** Members report posts; three reports hide a post until an
  admin reviews it. Admins work a queue across every community and keep or hide posts.
- **Two roles: user and admin.** Admins moderate and manage other admins from their
  profile. Owners set in configuration can never be removed, so the app can't lock itself out.
- **Dark by default.** The app opens dark for everyone; a sun button in the header switches
  to light, and the choice is remembered on that device.

## Engineering highlights

Each links to the code and the tests that prove it.

| | Code | Tests |
|---|---|---|
| Feed ranking with top-k selection on a bounded min-heap, O(N log k) | [`FeedRanker.cs`](src/PrayerApp.Domain/Ranking/FeedRanker.cs) | [`FeedRankerTests`](tests/PrayerApp.Tests/Domain/FeedRankerTests.cs) |
| Stable cursor pagination while scores change mid-scroll, with no server state | [`FeedCursor.cs`](src/PrayerApp.Api/Common/FeedCursor.cs), [`PostEndpoints.cs`](src/PrayerApp.Api/Posts/PostEndpoints.cs) | [`RankedFeedTests`](tests/PrayerApp.Tests/Integration/RankedFeedTests.cs) |
| Rotating refresh tokens in an httpOnly cookie, with reuse (theft) detection | [`RefreshTokenService.cs`](src/PrayerApp.Api/Auth/RefreshTokenService.cs) | [`AuthFlowTests`](tests/PrayerApp.Tests/Integration/AuthFlowTests.cs) |
| Race-safe counters: one response per user, counter always equal to its rows | [`AcknowledgmentEndpoints.cs`](src/PrayerApp.Api/Acknowledgments/AcknowledgmentEndpoints.cs) | [`AcknowledgmentTests`](tests/PrayerApp.Tests/Integration/AcknowledgmentTests.cs) |
| Transactional outbox: a notification is saved with the response that causes it, survives restarts, and is drained in batches by a `BackgroundService`; rows are claimed with `UPDLOCK, READPAST` so several workers never deliver one twice, and a row that keeps failing is set aside instead of blocking the rest | [`NotificationProcessor.cs`](src/PrayerApp.Api/Notifications/NotificationProcessor.cs), [`AcknowledgmentEndpoints.cs`](src/PrayerApp.Api/Acknowledgments/AcknowledgmentEndpoints.cs) | [`NotificationOutboxTests`](tests/PrayerApp.Tests/Integration/NotificationOutboxTests.cs), [`NotificationTests`](tests/PrayerApp.Tests/Integration/NotificationTests.cs) |
| Fan-out on write: one `INSERT … SELECT` notifies every supporter, atomically | [`PostUpdateEndpoints.cs`](src/PrayerApp.Api/Posts/PostUpdateEndpoints.cs) | [`PostUpdateTests`](tests/PrayerApp.Tests/Integration/PostUpdateTests.cs) |
| Live updates over SignalR: payload-free hints sent after commit, JWT-authenticated sockets that close when the token expires, polling only while disconnected | [`LiveUpdatesHub.cs`](src/PrayerApp.Api/LiveUpdates/LiveUpdatesHub.cs), [`LiveConnection.cs`](src/PrayerApp.Client/Services/LiveConnection.cs) | [`LiveUpdatesTests`](tests/PrayerApp.Tests/Integration/LiveUpdatesTests.cs) |
| Auto-hide that still triggers when reports arrive at the same moment | [`ModerationEndpoints.cs`](src/PrayerApp.Api/Moderation/ModerationEndpoints.cs) | [`ModerationTests`](tests/PrayerApp.Tests/Integration/ModerationTests.cs) |
| Admin checks against the database, not the token, and a lock that prevents zero admins | [`AdminAuthorization.cs`](src/PrayerApp.Api/Admin/AdminAuthorization.cs), [`AdminEndpoints.cs`](src/PrayerApp.Api/Admin/AdminEndpoints.cs) | [`AdminTests`](tests/PrayerApp.Tests/Integration/AdminTests.cs) |
| Private images through unguessable URLs; formats detected from the bytes | [`PostImageEndpoints.cs`](src/PrayerApp.Api/Posts/PostImageEndpoints.cs), [`ImageFormats.cs`](src/PrayerApp.Api/Common/ImageFormats.cs) | [`PostImageTests`](tests/PrayerApp.Tests/Integration/PostImageTests.cs) |
| Link validation against `javascript:`, `user@host` tricks and lookalike domains | [`PostLinks.cs`](src/PrayerApp.Shared/Contracts/Posts/PostLinks.cs) | [`PostLinksTests`](tests/PrayerApp.Tests/Shared/PostLinksTests.cs) |

145 tests, including integration tests against a real SQL Server started by Testcontainers.
CI builds with warnings as errors, runs every test, and fails if a model change is missing
its migration.

## Architecture

```mermaid
flowchart LR
    subgraph Browser
        Client["Blazor WebAssembly client<br/>PrayerApp.Client"]
    end

    subgraph API["ASP.NET Core API · PrayerApp.Api"]
        Endpoints["Minimal API endpoints<br/>auth · posts · responses · updates<br/>moderation · admin · profile"]
        Processor["NotificationProcessor<br/>BackgroundService"]
        Hub["LiveUpdatesHub<br/>SignalR"]
    end

    DB[("SQL Server 2025<br/>via EF Core")]
    Shared["PrayerApp.Shared<br/>DTOs · enums · policies"]
    Domain["PrayerApp.Domain<br/>entities · rules · FeedRanker"]

    Client -- "JWT bearer · refresh cookie" --> Endpoints
    Client -. "img src: capability URL" .-> Endpoints
    Endpoints --> DB
    Endpoints -- "response + outbox row,<br/>one transaction" --> DB
    Endpoints -. "after commit: wake up" .-> Processor
    Processor -- "drain outbox in batches" --> DB
    Endpoints -- "after commit" --> Hub
    Processor --> Hub
    Hub -. "WebSocket: refetch hints" .-> Client
    Client -.- Shared
    Endpoints -.- Shared
    Endpoints -.- Domain
```

The client and API share one copy of the rules that both sides need (which responses fit
which post, link validation, size limits) through `PrayerApp.Shared`, so a button the client
shows and a request the API accepts can't disagree. `PrayerApp.Domain` holds entities and
pure logic such as the ranker, with no EF Core or web dependencies, so it's unit-tested in
isolation.

## Interface

- **Dark by default.** Every visitor starts in dark mode, whatever their device prefers. The
  sun/moon toggle stores a light choice in `localStorage`, and a tiny inline script applies it
  before the first paint, so there's no flash of the wrong theme. Brand green `#006039` stays
  the solid fill in both themes; links and buttons lighten to `#4fb98a` on dark.
- **One stylesheet of tokens.** Every color is a CSS custom property with a light and a dark
  value, in [`app.css`](src/PrayerApp.Client/wwwroot/css/app.css). Colors painted on solid
  green (white text, the gold of the Gratitude card) get their own fixed tokens, because a
  value that reads on gray can vanish on green.
- **The staircase is the brand.** Seven steps, each 12% taller than the last, appear as the
  logo, the home page and signed-out landing, the loading screen and, shrunk, the mark on
  empty states and the 404 page. One CSS rule sets each step's height from its position
  (`28% + i × 12%`); on a phone the staircase turns on its side. The loading screen needs no
  JavaScript: a green row of pillars is clipped to Blazor's load percentage.
- **Glass surfaces.** The header, the docked community panel and cards are translucent with
  a backdrop blur and a lit top edge, over fixed green glows so the blur has something to
  work on. Browsers without `backdrop-filter` fall back to solid surfaces.
- **An accessibility floor.** Text meets 4.5:1 contrast in both themes, measured through the
  glass layers rather than eyeballed. Focus rings are opaque (6.4:1 light, 7.4:1 dark), every
  page has an `h1` that focus moves to on navigation, there's a skip-to-content button, and
  all motion stops for people who ask their device to reduce it.
- **System fonts, no component library, no icon set.** Each device's own interface font,
  plain Razor components and hand-written CSS. Solid buttons are kept for the one committing
  action on a screen; repeated per-row actions are quiet outlines.

## Screenshots

![A 16-second walkthrough: the landing staircase rises, Maria signs in, opens Health & Healing from her seven havens, and responds "Praying for you" to a post](docs/screenshots/demo.gif)

![A community page: the community and composer docked on the left, the ranked feed on the right](docs/screenshots/community.jpg)

| Your seven havens | Communities |
|---|---|
| ![The signed-in home page: seven numbered pillars, green for the communities you have joined and clear glass for the rest](docs/screenshots/home.jpg) | ![The Communities page: green cards with Join and Leave, and Gratitude & Answered Prayers as a full-width gold card](docs/screenshots/communities.jpg) |

| Post with updates | Moderation queue |
|---|---|
| ![A post with its update timeline and response breakdown](docs/screenshots/post.jpg) | ![The admin moderation queue with report reasons](docs/screenshots/moderation.jpg) |

<p align="center"><img src="docs/screenshots/mobile.jpg" alt="The community feed on a phone, with the composer folded into a share bar" width="280"></p>

## Design notes

**Feed ranking** ([`FeedRanker.cs`](src/PrayerApp.Domain/Ranking/FeedRanker.cs)). Each
active or answered post is scored

```
score = (VelocityWeight × (responses in last 24h + 1) + UrgencyWeight × urgent) / (age hours + 2) ^ Gravity
```

so posts rise with recent support, urgency gives a head start that decays like everything
else, and age pulls everything down. The page is selected with a bounded min-heap that
holds only the best k posts seen so far: O(N log k) time and O(k) memory, instead of sorting
all N candidates. Weights live under `Ranking` in `appsettings.json`.

**Stable pagination over changing scores.** Every page of one scroll session is ranked *as
of* the instant the first page was requested; that timestamp travels in the cursor, and only
posts and responses that existed then count. The ranking is reproducible from the database,
so page N+1 is simply "everything ranked after the last post shown": no duplicates or gaps
when scores shift mid-scroll, and no server-side session state.

**Consistency under concurrency.** A response row and its post's counter commit in one
transaction, with the increment done in SQL (`count = count + 1`) to avoid lost updates. A
unique index on (post, user) is the final guard against double taps. Removing a response
decrements only if the `DELETE` actually removed a row, so ten simultaneous removes
decrement once.

**Notifications, two ways.** Response notifications go through a transactional outbox: the
response and a `NotificationOutbox` row commit together, then a hosted `BackgroundService`
drains the table in batches with retry and exponential backoff, deleting each row in the
same transaction that writes its notification. Nothing is lost to a restart; the processor
drains whatever is left when it starts. The writer skips responses withdrawn before it ran
and duplicate events, so processing the same event twice still produces one row.
Withdrawing a response cancels its pending row first and touches the post's counter last,
an order chosen to avoid deadlocking with the processor. Under heavy concurrency SQL Server
can still pick a victim, so the withdrawal reruns its whole transaction when it does (the
race is covered by a test). Post updates take the
other path, fan-out on write: the update and a notification for every current supporter are
inserted in one transaction by a single `INSERT … SELECT`, one round trip whether three
people responded or three thousand.

**Moderation.** A post's moderation status is separate from its author's status, so an
answered post can be hidden and comes back answered. At three open reports a post is hidden
pending review. That check is a conditional `UPDATE` run *after* the report commits: inside
the report's transaction, simultaneous reports would either deadlock on each other's rows or
each count only themselves and never cross the threshold. Reporters are never revealed, and
a reporter isn't told whether their report triggered the hide. A filtered index covers only
open reports, so the queue stays fast as resolved reports pile up.

**Roles.** Admin is an ASP.NET Core Identity role, or an owner email in configuration. The
`Admin` authorization policy checks the database on every request instead of trusting a role
claim in the 15-minute JWT, so a demoted admin loses access on their next request. Admins
can't demote themselves, and every role change first takes a lock on the single Admin role
row, so two admins demoting each other at the same instant can't leave the app with none.

**Private images.** An `<img>` tag can't send a bearer token held in memory, so images are
served at unguessable URLs (`/images/{random GUID}`) that are only handed to people who can
see the post: a capability URL, like a signed S3 link. Archiving, hiding or replacing a post's
image turns the old URL off. The browser resizes and re-encodes photos before upload, which
also strips location metadata, and the server identifies formats from their first bytes,
refusing anything but JPEG, PNG and WebP (SVG can carry script).

**Privacy by construction.** Anonymous authors' names are removed inside the SQL projection,
so they never leave the database for other viewers. Authors see response counts, never
names. Reporter and admin identities are kept for accountability but never returned.

## How it was built

Built solo over evenings and weekends, starting in October 2026, as a way to learn C#,
ASP.NET Core, EF Core and Blazor coming from JavaScript, TypeScript, React and Node.

1. **Backend first.** The API, data model and the hard parts: the ranked feed with stable
   cursors, rotating refresh tokens, race-safe counters, the transactional outbox,
   moderation and roles, each with integration tests against a real SQL Server.
2. **A product, not a prototype.** The working name became Seventh Haven, and the seven
   communities became the brand: the staircase home page, glass surfaces over green glows,
   and a frontend rebuilt page by page around it.
3. **Polish and an audit.** Dark by default with a remembered toggle, branded empty states
   and loading screen, quieter buttons, and an accessibility pass with measured contrast.
4. **Showcase.** The seven-step logo, dark screenshots and this README.

Visual decisions were made by mocking two or three options live in the browser and picking
one, which is why there are no icons and why the seventh card is gold.

## Running locally

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download) and
[Docker Desktop](https://www.docker.com/products/docker-desktop/)
(on Apple Silicon, enable *Use Rosetta for x86/amd64 emulation*).

1. **Start SQL Server**
   ```bash
   cp .env.example .env        # then set a strong SA_PASSWORD
   docker compose up -d
   ```

2. **Give the API its secrets** (stored outside the repo via user secrets)
   ```bash
   dotnet user-secrets set "ConnectionStrings:Default" \
     "Server=localhost,1433;Database=PrayerApp;User Id=sa;Password=<SA_PASSWORD>;TrustServerCertificate=True;Encrypt=True" \
     --project src/PrayerApp.Api
   dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 64)" --project src/PrayerApp.Api
   ```

3. **Run** (two terminals)
   ```bash
   dotnet run --project src/PrayerApp.Api --launch-profile http      # http://localhost:5160
   dotnet run --project src/PrayerApp.Client --launch-profile http   # http://localhost:5137
   ```
   In Development the API applies migrations on startup, so there's no separate database step.

4. **Optional: make your own account an owner** (an admin who can't be removed). Index 0 is
   already the demo user in `appsettings.Development.json`, so add yours at index 1:
   ```bash
   dotnet user-secrets set "Admin:Emails:1" "you@example.com" --project src/PrayerApp.Api
   ```

## Demo data

In Development the API seeds sample users, posts, responses, updates and reported posts on
first start (`Demo:SeedOnStartup` in `src/PrayerApp.Api/appsettings.Development.json`), so the
app opens onto a living feed and a moderation queue with something in it. Sign in at
http://localhost:5137 with:

| Email | Password |
|---|---|
| `demo@prayerapp.local` | `PrayerDemo2026` |

The demo user is an owner, so it sees Moderation and Admin under its profile. Sixteen other
demo users (`maria@`, `james@`, `priya@`, `hana@`, `elena@`, `marcus@` and more, all
`@prayerapp.local`) share the password, which makes it easy to try both sides of a flow in two
browser windows. Seeding is idempotent and comes in waves, so pulling a newer version adds
its new demo content to an existing database without a reset.

To fill your own registered accounts with posts and responses too, list them under
`Demo:PersonalAccounts` in user secrets. To start over: `docker compose down -v && docker
compose up -d`, then restart the API.

## Known limitations

- An outbox row that keeps failing on its own is set aside with its error in the
  `NotificationOutbox` table; there's no screen to inspect or replay these yet.
- Live updates run in one API process. Running several instances would need a SignalR
  backplane (Redis or Azure SignalR) so a hint reaches users connected to another instance.
- Admin status for live moderation hints is checked when a connection opens, so a promotion
  or demotion applies on the next connection (at most one 15-minute token later).
- The ranked feed considers the newest 500 posts from the last 30 days per community. My
  posts returns at most 100, the moderation queue 50 and the admin user search 50, without paging.
- Images are stored in SQL Server, fine at this scale; larger deployments would move them to
  blob storage behind a CDN.
- Posting with a photo is two requests (create, then upload). If the upload fails the post
  still exists, and the composer says so.
- Login responds slightly faster for unknown emails, and registration reveals whether an
  email is taken (account enumeration).
- Two tabs refreshing the session at the same instant look like token theft and sign the user out.
- Owners are set only in configuration, and there's no screen listing posts an admin hid
  without any reports.
- The Blazor client has no automated UI tests; it's verified by hand in the browser.
- Locally the API connects as `sa`; a least-privilege SQL login would be better.

## Tests

```bash
dotnet test
```

Docker must be running: the integration tests start a throwaway SQL Server container.

## Project layout

| Project | Purpose |
|---|---|
| `src/PrayerApp.Domain` | Entities and pure domain logic: rules, the feed ranker (no EF Core) |
| `src/PrayerApp.Shared` | Request/response records, enums and policies shared by API and client |
| `src/PrayerApp.Api` | Minimal API endpoints, EF Core `AppDbContext`, migrations, background notification processor |
| `src/PrayerApp.Client` | Blazor WebAssembly front end |
| `tests/PrayerApp.Tests` | xUnit unit tests and Testcontainers integration tests |
