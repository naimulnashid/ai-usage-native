# <img src="src/UsageApp/Assets/app-icon.svg" alt="AI Usage app icon: three ascending bars on a black tile" width="40" height="40" align="absmiddle"> AI Usage (native)

[![CI](https://github.com/naimulnashid/ai-usage-native/actions/workflows/ci.yml/badge.svg)](https://github.com/naimulnashid/ai-usage-native/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/naimulnashid/ai-usage-native)](https://github.com/naimulnashid/ai-usage-native/releases/latest)
[![MIT license](https://img.shields.io/github/license/naimulnashid/ai-usage-native)](LICENSE)
[![Website](https://img.shields.io/badge/website-live-D97757)](https://ai-usage-native-site.vercel.app/)

A native Windows app that shows how much **Claude Code**, **Codex** and
**Antigravity** you use:
tokens, estimated cost and approximate runtime, overall, per project and per
day. It reads the agents' own transcript files on your PC, and nothing leaves
the machine.

> **Status:** in active development, built for my own setup. Updates can change how usage is counted and shown, so check the release notes before updating. It needs Claude Code, Codex or Antigravity used on this PC; without their transcripts it has nothing to show.

## Tour and screenshots

[![Watch the tour: the All agents overview with estimated spend, tokens and runtime, under a play button](docs/tour.webp)](https://ai-usage-native-site.vercel.app/#tour)

**[Watch the tour](https://ai-usage-native-site.vercel.app/#tour)** (1:55, narrated, with captions).

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-claude-light.webp">
  <img src="docs/screenshots/overview-claude.webp" alt="The whole Claude Code overview, top to bottom: total estimated spend, tokens and runtime; daily spend; cost by model; activity cards; the six-month heat map of spend; daily spend by model; runtime by day of week and by time of day; daily spend by project; token detail and model prices">
</picture>

<details>
<summary><b>The projects page, Codex, Antigravity and All agents</b></summary>

Projects open with rings of the share of spend and of tokens, because a ranked
list looks the same whether the top project is 60% of your spend or 15%. The two
rank projects differently: cached prompts are most of the tokens at a tenth of
the price. Each project is drawn in
its own colour - its logo's, or one you pick - and a slice opens it.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/projects-claude-light.webp">
  <img src="docs/screenshots/projects-claude.webp" alt="The projects page: share-of-spend and share-of-tokens donuts in per-project colours above the ranked list of projects, each with its share bar by model and its options menu">
</picture>

Codex gets its own accent. Its figure is what its tokens would cost through the
OpenAI API: on a flat ChatGPT subscription they were never billed individually
(see [the two cost figures](#the-cost-figures-mean-different-things)).

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-codex-light.webp">
  <img src="docs/screenshots/overview-codex.webp" alt="The whole Codex overview, in its own teal accent, headed by its total estimated spend">
</picture>

Antigravity gets Google blue. Its figure is what its tokens would cost through
each model's own API (Google's for Gemini, Anthropic's for Claude); Antigravity
itself is billed by plan.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-antigravity-light.webp">
  <img src="docs/screenshots/overview-antigravity.webp" alt="The whole Antigravity overview, in its own blue accent, headed by its total estimated spend, with Gemini and Claude models">
</picture>

All agents adds the three together, in violet, a project used from several
agents counted once. Every total keeps its split by agent beside it, because
the three figures do not mean the same thing.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-combined-light.webp">
  <img src="docs/screenshots/overview-combined.webp" alt="The All agents overview in violet: estimated spend at API rates with each agent's share under it, daily combined spend, then daily spend by agent stacked in the three agents' colours">
</picture>

</details>

The images follow GitHub's theme: dark or light, as the app draws them.

> **Every number in the tour and those images is invented.** For the images,
> `scripts\Capture-Readme.ps1` writes synthetic transcripts and captures each page from them, in both
> themes (see [Development](#development)). A real screenshot of this app would
> be a screenshot of somebody's projects, paths and spending.

## Features

- **Three agents, side by side**: Claude Code, Codex and Antigravity, each with
  its own pages and accent.
- **All agents**: the same pages with the three added together. A project used
  from more than one agent is one project there, matched by its folder, and
  every total shows its split by agent.
- **Tokens, estimated cost and runtime** overall, per project, per day and per
  model, with input, output, cache writes, cache reads and (for Codex and
  Antigravity) reasoning tokens kept apart.
- **Counts each message once.** Claude Code writes the same message to disk
  several times (streaming updates, resumed sessions), Codex repeats its
  running totals, and Antigravity can keep the same conversation in two
  folders; all are collapsed, so cost is not overstated.
- **Built-in rate cards** for every agent, including Claude Code's two cache
  lifetimes and the higher rates for long prompts on Codex (over 272K tokens)
  and Gemini 3.1 Pro (over 200K). A model the card does not know is flagged as
  unpriced, never counted as free, and can be given a price in the app.
- **History that outlives the transcripts.** The agents delete old transcript
  files (Claude Code after 30 days by default); the app keeps a daily archive
  of the numbers, so past days do not vanish from the totals.
- **Charts**: daily spend with unusual days marked, cost by model, six-month
  heat map and daily columns by model, each in spend or tokens, runtime by day of week and by time of day, daily spend by project, and rings of the share of spend and of tokens on the Projects page.
- **Projects**: rename, merge, hide, a logo and a colour for each, and a page
  per project with its own charts and a day-by-model table.
- **Model prices**: set a price, a display name and a colour for any model,
  and drag the table into your own order (or use the Up and Down keys on a
  row's grip).
- **Lives in the tray** with today's spend for each agent, refreshes itself
  when transcripts change, and can start at login. The tray icon is a small
  process of its own (20 to 27 MB of private memory on the author's PC,
  measured 2026-11-11); the window's memory is given back when it closes.
- **Dark and light themes** (or follow Windows), and page zoom from 50% to
  200%.

## Installation and getting started

### Download

Windows 10 version 2004 or later, x64. Both downloads carry their own .NET and
Windows App SDK runtime, so nothing else needs installing.

**Install (recommended):** get `AIUsage-<version>-win-x64-setup.exe` from the
[latest release](https://github.com/naimulnashid/ai-usage-native/releases/latest)
and run it. It installs for your Windows account only, so it needs no
administrator rights: the app goes to `%LOCALAPPDATA%\Programs\AI Usage`, with
a Start menu entry and an entry under **Settings → Apps → Installed apps**. To
update, run a newer setup: it closes the running app and replaces it, and your
settings and history are kept.

**Portable:** get `AIUsage-<version>-win-x64.zip` instead, unzip it anywhere,
and run **`AIUsage.exe`** in the `AI Usage` folder. Nothing is installed: no
Start menu entry, and no Installed apps entry.

The downloads are not code-signed, so SmartScreen will say it does not
recognise the app: **More info → Run anyway**.

**Smart App Control** blocks it outright when it is **On**: it lets an unsigned
app run only if Microsoft's app intelligence already rates it safe, and today it
does not rate this one. Building it yourself does not get round this, since
your own build is unsigned too. To run the app, turn Smart App Control off in
**Windows Security → App & browser control → Smart App Control**. Since the
April 2026 Windows 11 update it can be turned back on later; on older builds,
turning it off could only be undone by resetting Windows. With it on
**Evaluation** or **Off**, nothing extra is needed. Signing is being
considered.

### Build and install from source

For contributors, or to run your own changes; to use the app, the setup above
is all you need. Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) to build
(Visual Studio is not needed) and [Git](https://git-scm.com/download/win) to
get the source. In PowerShell:

```powershell
git clone https://github.com/naimulnashid/ai-usage-native.git
cd ai-usage-native
powershell -ExecutionPolicy Bypass -File scripts\Install.ps1
```

Without Git, use **Code → Download ZIP** on the repository page instead, unzip
it, and run the last line from the unzipped folder.

**Keep the folder's path short**, under about 100 characters (`C:\src` is
fine): the build writes files up to 150 characters deep inside it, and a
longer path runs into Windows' 260-character limit and fails with "Could not
find file".

That publishes a self-contained build and installs it where the setup does,
with the same Start menu and Installed apps entries; either one replaces the
other. Run the same command again to update.

Windows 10 version 2004 or later, x64. Built and tested on Windows 11. The
build is unsigned, so Smart App Control blocks it the same way it blocks the
download (see [Download](#download)).

### First run

The setup offers to open the app when it finishes; after that, open **AI
Usage** from the Start menu (or `AIUsage.exe` from the zip). It finds
the transcripts in their default folders on its own, `%USERPROFILE%\.claude\projects\`
for Claude Code, `%USERPROFILE%\.codex\sessions\` for Codex (the older
sessions it compresses included) and
`%USERPROFILE%\.gemini\antigravity\conversations\` for Antigravity (plus the
older IDE build's `antigravity-ide\conversations\`), and shows the overview for
Claude Code. Switch agents from the sidebar.

### Uninstall

Use **Uninstall** on its entry in **Settings → Apps → Installed apps**, however
it was installed (a source install can also run `scripts\Install.ps1
-Uninstall`). It closes the app and removes it, its Start menu entry and its
start-at-login entry. Your settings, archive and logos are kept, in the data
folder: `%LOCALAPPDATA%\AI Usage Native`, or the folder `AIUSAGE_DATA_DIR`
names if you have set it.

To remove them too, delete that folder, or from a source checkout run
`scripts\Install.ps1 -Uninstall -RemoveData`, which deletes only the files the
app wrote there (those listed under [Configuration](#configuration), plus
project logos), and a folder only once that leaves it empty, so other files
in a folder you chose with `AIUSAGE_DATA_DIR` are left alone, even inside its
`config\`, `history\` or `cache\`.

The zip download is not installed at all: exit it from the tray and delete its
folder.

## Configuration

No configuration is needed: the app works with its defaults. What it does
let you change lives in `%LOCALAPPDATA%\AI Usage Native\`, or the folder
`AIUSAGE_DATA_DIR` names (**Settings → Open settings folder** opens its
`config\` folder). Most of it is written by the app itself;
the `config\` files are yours to edit:

| File | What |
|---|---|
| `config\settings.json` (also set from the **Settings** menu) | `localUtcOffsetHours`, `weekStartsOn` (`monday`/`sunday`/`saturday`), `maxIdleGapMinutes`, `projectDonutSlices` (projects named in each of the Projects page's donuts and legends before Others; default 9) |
| `config\projects.json`, `config\codex-projects.json`, `config\antigravity-projects.json` | `merge` a renamed folder's history into its new name; `displayNames` |
| `config\pricing.json`, `config\codex-pricing.json`, `config\antigravity-pricing.json` | a rate card that replaces the built-in one |
| `model-settings.json`, `codex-model-settings.json`, `antigravity-model-settings.json` | prices, colours and names set in the Model prices table, and its row order |
| `project-colors.json`, `codex-project-colors.json`, `antigravity-project-colors.json` | colours picked for projects with **Change colour…** |
| `project-settings.json`, `codex-project-settings.json`, `antigravity-project-settings.json` | merges and names set with **Merge into…** and **Rename…**; for one project they win over `projects.json` |
| `combined-project-settings.json`, `combined-project-colors.json`, `combined-hidden-projects.json` | the same, set on **All agents** |
| `history\` | the daily archive that keeps days after the agents delete their transcripts |
| `cache\` | the numbers read from each transcript, so a refresh reads only the changed ones; safe to delete |

Every key is optional. Refresh after editing. Examples with placeholder values:
[`settings.json`](docs/config-examples/settings.json) and
[`projects.json`](docs/config-examples/projects.json) (the same shape serves
`codex-projects.json` and `antigravity-projects.json`). A rate card has the
shape of the built-in ones, [`pricing.json`](src/UsageCore/Pricing/pricing.json)
(Claude Code), [`codex-pricing.json`](src/UsageCore/Pricing/codex-pricing.json)
and [`antigravity-pricing.json`](src/UsageCore/Pricing/antigravity-pricing.json); a card in
`config\` replaces the built-in one wholesale, so to price one model, use the
Model prices table instead. When a price changes, give the model a `changes`
list, as [`codex-pricing.json`](src/UsageCore/Pricing/codex-pricing.json) does
for GPT-5.6 Sol, rather than editing the old rate: each day is priced at the
rate in force on it.

Two environment variables move the transcript folders the app reads, as they
do for the agents themselves: `CLAUDE_CONFIG_DIR` and `CODEX_HOME`.
Antigravity reads no such variable, so the app has its own:
`AIUSAGE_ANTIGRAVITY_HOME`, the folder that holds `antigravity\` (by default
`%USERPROFILE%\.gemini`). `AIUSAGE_DATA_DIR` moves everything the app writes.

## Usage

- **Sidebar**: switch between All agents (where the window opens), Claude Code, Codex and Antigravity. **Top bar**: Overview and
  Projects (a project's page names it there too), Refresh (or F5), the theme
  button and Settings. **Alt+1** to **Alt+4** switch agents. **Backspace** or
  **Alt+Left** goes back from a project's page to Projects, and from the heat
  map's full history to the page it was opened from.
- **Projects page**: filter the list by name or folder (**Ctrl+F** or **/**
  jumps to the box; a click elsewhere lets go of it), sort it by spend, tokens,
  runtime, active days or name, and show it as a **List** or a **Grid** of four
  a row (the choice is remembered). Each card is washed with its project's
  ring colour. Pointing at a project in either ring lights it up in
  both. A project's
  name opens it wherever it appears: the overview's Largest project, and the
  Longest chat and Peak tokens cards.
- **Zoom** like a browser: **Ctrl+Plus** / **Ctrl+Minus**, **Ctrl+mouse wheel**,
  and **Ctrl+0** to reset, from 50% to 200%. The page reflows rather than
  scrolling sideways, and the level is remembered. The same commands are in the
  Settings menu.
- **The tray icon** shows today's spend for each agent. Closing the window
  keeps the app there; right-click the icon to exit. The window is a separate
  process that ends when it closes, so opening it again reads the transcripts
  afresh before the numbers appear.
- **Refresh when new data lands** is on by default: while an agent is
  writing, its numbers update at most once a minute.
- **Start at login** is in Settings and in the tray menu. It starts straight to
  the tray.
- **A project's ⋯ menu** is on its card and at the top right of its own page.
- **Project logos**: in a project's ⋯ menu choose **Set logo…**, or drag an
  image onto its card. SVG, PNG, JPG, WebP, GIF, BMP and ICO all work. Logos
  live in `%LOCALAPPDATA%\AI Usage Native\project-logos\<agent>\`, one file per
  project named after it (`My App.svg`); dropping files there works too, and
  **Import project logos…** copies in a whole folder.
- **Hide from project list** (⋯ menu) hides a project from the list only. Its
  spend still counts in every total and chart.
- **Rename…** (⋯ menu) changes the name a project is shown under. Only the
  label changes - the folder is left alone - and logos are matched by the new
  name. **Reset** goes back to the folder's name.
- **Merge into…** (⋯ menu) counts one project as part of another - a folder
  that moved, or a private and a public copy of the same work. Its spend,
  sessions and history join the chosen project under that project's name; no
  total changes. **Unmerge**, in the merged project's menu, separates them
  again, except for days whose transcripts are already gone.
- **Project colours**: the charts split by project (the Projects page's donuts
  and the overview's Daily spend by project) draw each project in its own
  colour - the one you pick with **Change colour…** in its ⋯ menu (a colour
  picker with a hex field), else its logo's dominant colour with the logo's
  background left out, else one from a fixed palette. Click a donut slice or a
  legend row to open that project.
- **Cost | Tokens**, in the top bar, switches every chart that can count either:
  the daily ones, the heat map and its full history (**Expand**), and the ranking
  by model, on the overview and on each project's page. It holds from page to
  page, and each launch opens on Cost. Rates fall over time, so a day of the same
  work costs less later; tokens show how much was done, cache reads included.
- **By day of week** and **By time of day**, side by side after Daily spend by
  model on the overview and on each project's page: the average runtime of each day
  of the week, and of each four-hour block of the day, so you can see which
  days and which hours you work most. Each averages the days in the range,
  quiet days included; the week starts on `weekStartsOn`. Hover a column for
  its total and how many days it rests on. Days archived before 0.17.0 have no
  hours, so By time of day leaves them out.
- **Daily spend by project**, after By day of week on the overview: spend stacked
  by project over the last 30 days, the last 90, or every day on record.
- **Theme**: the sun or moon button beside Settings switches between dark (the
  default) and light in one click; **Settings → Theme** can follow the
  Windows setting instead.
- **The Settings menu** also sets the **First day of the week**, the **Day
  boundary** (this PC's time zone, or **Set manually…** to type an offset), the
  **Idle cutoff** and how many **Projects in each ring** are named (a preset, or
  **Custom…** to type a number), and lists the **Keyboard shortcuts**,
  each beside what it does. A choice writes `config\settings.json`, keeping
  everything else in that file, and re-reads the transcripts.
- **Model prices**, the last panel on the overview, lists
  each model's rate. **Set price** (or **Edit**) gives a model the rate card
  does not know yet a price of its own: it wins over the card, and every figure
  is recomputed with it, archived days included. A price the vendor has changed
  is noted under the table, and each day keeps the one that applied to it. The same editor renames the
  model everywhere it is shown and picks its colour from shades of the agent's
  accent. Drag a row by its handle to reorder the table; **Default order** puts
  the dearest first again.
- **A project page** has the overview's sections in the overview's order, for
  that project - without the third row of activity cards and the price table,
  and with its stacked charts opening on every day - followed by a
  day-by-model table.
- **All agents** (first in the sidebar) has the same Overview and Projects
  pages with every agent's usage, plus **Daily spend by agent**, without Model
  prices (prices are set on each agent's own page). Projects are matched by
  working folder, and a merge made on an agent's page carries over; **Merge
  into…** on this view joins what the folders miss (a folder renamed between
  agents) without changing the agents' own pages. Renames, colours, logos and
  hiding work as on an agent's page; a project with no logo or colour of its
  own here takes the one an agent's page gave it.

### The cost figures mean different things

| Agent | Headline | Meaning |
|---|---|---|
| Claude Code | Total estimated spend | Tokens priced at Anthropic's per-token API rates |
| Codex | Total estimated spend | What these tokens would cost through the OpenAI API. On a ChatGPT subscription this is not what you paid. |
| Antigravity | Total estimated spend | What these tokens would cost through each model's own API (Google's for Gemini, Anthropic's for Claude). Antigravity is billed by plan, so this is not what you paid. |

All agents adds them anyway, and says so: its headline reads "Estimated spend
at API rates", and every total sits beside its split by agent. Read it as what
all of the usage would cost at API rates, not as money spent.

### Caveats

- **Estimates, not bills.** Rates come from the built-in rate cards; the Cost
  by model panel says when each was last verified. A model missing from the
  card is flagged as unpriced, never counted as free, until you set its price.
  Claude Code's `<synthetic>` placeholder (a turn with no API call) is not
  counted as a model or a message.
- **Runtime is approximate**: the sum of gaps between transcript lines, with
  gaps over 30 minutes treated as time away.
- **Codex fast mode** doubles API rates and is not recorded in the
  transcripts, so heavy fast-mode use would cost more than shown.
- **Codex long prompts are priced as OpenAI bills them.** On the models whose
  card entry has a `longContext` tier, a request whose prompt is over 272K
  tokens costs 2x the input and cache rates and 1.5x output; each request is
  checked on its own. Cache-write rates are on the card too, though Codex has
  not logged a cache write so far.
- **Antigravity's files have no published format.** The app reads its
  conversation databases by field numbers worked out from real files, and
  checks each request against the copy of its usage on the conversation's
  steps; `aiusage parse antigravity` reports any mismatch. Some usage names its
  model only by an internal number. The two seen so far, the browser subagent
  and the summaries of long conversations, are priced as Gemini 2.5 Pro and
  Gemini 2.5 Flash, which Antigravity's own settings point to (the rate card
  says how they were identified). Any other number shows as `(model N)`,
  unpriced, until you give it a price.
- **A price change follows your day, not the vendor's.** The card dates each
  change, and a day is the app's own, so a few hours around a change can be
  priced at the other rate.

## Tech stack and architecture

C# on .NET 10. The app is WinUI 3 (Windows App SDK), unpackaged and
self-contained. A native port of the
AI Usage Dashboard web app (now retired),
sharing its design and its parsing rules but no code.

```mermaid
flowchart LR
  T["Transcripts<br/>.claude\projects, .codex\sessions,<br/>.gemini\antigravity\conversations"] --> P
  subgraph Core["UsageCore (net10.0, no UI)"]
    P["Parsers<br/>ClaudeParser, CodexParser,<br/>AntigravityParser"] --> R["Report<br/>tokens, cost, runtime"]
    C["Rate cards<br/>and settings"] --> P
    R <--> A["Daily archive"]
  end
  R --> App["UsageApp<br/>WinUI 3 pages, charts, tray"]
  R --> Cli["UsageCli<br/>aiusage parse, demo-data"]
```

| Part | What it does |
|---|---|
| [`src/UsageCore`](src/UsageCore) | Reads the transcripts, prices them, keeps the archive, and does the view math. No UI, so the CLI and the tests use it as is. Antigravity's SQLite files are read with [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/), read-only; Codex's compressed sessions with [ZstdSharp](https://github.com/oleg-st/ZstdSharp). |
| [`src/UsageApp`](src/UsageApp) | The WinUI 3 app. Pages are built in C# from one set of element builders; charts are drawn on XAML shapes rather than a chart library. [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia) draws SVG logos, [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) the tray icon. One exe runs as two processes: the tray icon, which never loads WinUI, and the window (`AIUsage.exe --dashboard`), which the tray starts and which ends when closed. |
| [`src/UsageCli`](src/UsageCli) | `aiusage parse <agent>` prints the diagnostics and totals; `aiusage demo-data` writes invented transcripts. |
| [`tests/UsageCore.Tests`](tests/UsageCore.Tests) | xUnit v3 tests for the parsers, pricing, archive and settings. Fixtures are written at run time. |
| [`installer/`](installer) | The [Inno Setup](https://jrsoftware.org/isinfo.php) script for the release's per-user setup.exe. |
| [`site/`](site) | The project site: Astro, on the Onyx design system, with every chart drawn live (see [site/README.md](site/README.md)). |

Numbers are recomputed on every refresh, reading only the transcripts that
changed. Transcript lines are
scanned as bytes, pulling out only the fields used, so a full parse stays
small in memory even when a line holds megabytes of tool output. Antigravity's
databases are opened read-only and only their metadata columns are read, never
the conversation content.

## Security and privacy

- **Nothing leaves the PC.** The app makes no network calls, opens no port,
  has no account and sends no telemetry. It asks for no API key, token or
  password, and stores none.
- **The window and the tray icon are two processes that talk over a local
  named pipe**, open to your Windows account only. It carries each agent's
  tooltip line (today's spend) and requests such as "exit"; nothing else from
  the reports.
- **It reads the transcripts and never changes them.** Only the folders above
  (or `CLAUDE_CONFIG_DIR` / `CODEX_HOME` / `AIUSAGE_ANTIGRAVITY_HOME`).
  Antigravity's databases are opened read-only.
- **What it stores**, in `%LOCALAPPDATA%\AI Usage Native\` (or the folder
  `AIUSAGE_DATA_DIR` names): numbers (tokens,
  cost, runtime per day, project and model), project names and their working
  folder paths, your settings, and the logos you add. Never prompts, code or
  other transcript content.
- **Not encrypted.** These are plain JSON files, protected only by your Windows
  account's file permissions: any program running as you can read them. Your
  project names and paths are in them.
- **Known limitations**: the build is unsigned (see [Download](#download)), and
  the archive keeps a project's name and path after its transcripts are
  deleted, until you remove the data folder.

To report a vulnerability, see [SECURITY.md](SECURITY.md); it also says what is
in scope.

## Development

Run these in PowerShell from the repository folder (`dotnet test` needs the
`global.json` there):

```powershell
dotnet build AIUsageNative.slnx
dotnet test --project tests\UsageCore.Tests\UsageCore.Tests.csproj
dotnet run --project src\UsageCli -- parse claude     # diagnostics and totals; or codex, antigravity
dotnet run --project src\UsageCli -- demo-data         # synthetic transcripts for every agent
```

`demo-data` prints four environment variables that point the app at the
invented transcripts. **Set all four**, including `AIUSAGE_DATA_DIR`, or the
invented days are merged into your real archive. A copy pointed at its own
data folder runs beside the one in your tray.

| Script | Does |
|---|---|
| `scripts\Install.ps1` | Builds a Release copy and installs it for this user (see [above](#build-and-install-from-source)) |
| `scripts\Package-Release.ps1` | Builds the release's setup.exe and zip into `artifacts\`. Needs [Inno Setup 6](https://jrsoftware.org/isinfo.php): `winget install --id JRSoftware.InnoSetup -e --scope user` |
| `scripts\Test-InstallSwap.ps1`, `scripts\Test-Setup.ps1` | Make an update fail partway, from source and through the setup, and check that the old version is still there. The second needs Inno Setup 6 |
| `scripts\Capture-Views.ps1` | Screenshots any page, at any scroll offset or top to bottom, on the demo data |
| `scripts\Capture-Readme.ps1` | Regenerates the screenshots above, in both themes |
| `npm ci` then `npm run build`, in `site\` | Builds the project site into `site\dist\` (Node.js 22.12+; see [site/README.md](site/README.md)) |
| `dotnet run scripts/make-social-preview.cs` | Redraws `.github/social-preview.png` |
| `dotnet run scripts/make-icon.cs` | Rebuilds `app.ico` from `app-icon.svg` |
| `dotnet run scripts/make-marks.cs` | Redraws the sidebar's icons (`Assets/Marks`) from `app-icon.svg` and `Assets/AgentMarks` |

## Contributing, license and support

- **Contributing**: issues and small pull requests are welcome; see
  [CONTRIBUTING.md](CONTRIBUTING.md) for how, and what to leave out of a bug
  report.
- **Support**: ask questions and report bugs in the
  [issue tracker](https://github.com/naimulnashid/ai-usage-native/issues).
  Report security problems privately, as [SECURITY.md](SECURITY.md) describes.
- **License**: [MIT](LICENSE), except for the third-party material below.

### Trademarks

Claude and Claude Code are trademarks of Anthropic. Codex and ChatGPT are
trademarks of OpenAI. Antigravity and Gemini are trademarks of Google. Their
marks in `src/UsageApp/Assets/AgentMarks` are the vendors' own files,
unmodified, except Antigravity's: Google ships only an app icon, so
`antigravity.png` is its glyph alone, lifted off the icon's white tile. The app
shows PNG renderings of the SVGs, from `src/UsageApp/Assets/Marks`. This
project is not affiliated with or endorsed by any of them. Geist is © Vercel, under the SIL Open Font License
(`src/UsageApp/Assets/Fonts/OFL.txt`). The score cards' icons are
[Lucide](https://lucide.dev)'s (`src/UsageApp/Assets/Lucide-LICENSE.txt`).
