# Changelog

What changed in each release that you can see or use. Earlier releases are
described on the [releases page](https://github.com/naimulnashid/ai-usage-native/releases).

## 0.28.5 - 2026-12-31

- **The text beside a project's "Hidden" mark is level with it.**

## 0.28.4 - 2026-12-31

- **A project's page starts with its figures.** The way back, the project's logo, name and folder, and the
  "..." menu share one row above the spend card, which used to hold them. A merged project lists what it
  includes under the "i" after its folder. The full-history heat map's page has the same row.
- **The back button and that "..." are outlined**, so they look like buttons and are easier to hit.

## 0.28.3 - 2026-12-31

- **The full-history heat map is always full width.** Its last six months end today, as on the Overview,
  and the days before your first are empty squares. The newest weeks used to sit alone in a mostly empty map.

## 0.28.2 - 2026-12-31

- **The sidebar shows the app's icon beside its name**, next to the menu button, which is now level with
  the top bar.

## 0.28.1 - 2026-12-30

- **Pointing at a bar shows it.** The band behind a hovered bar could hardly be seen, above all in the
  light theme.

## 0.28.0 - 2026-12-30

- **The heat map answers questions.** Hover a square of its legend and only the days in that range
  stay bright, with how many there are; click it to keep them lit.
- **Each day's tooltip shows both its cost and its tokens, and the model most of it went to.**
- Today is outlined, and the arrow keys move from day to day.

## 0.27.2 - 2026-12-30

- **One changed setting can no longer reset the others.** When the settings file could not be
  read at that moment, the app saved its defaults over it.
- The same for your own model prices, colours and names, and for projects renamed, merged,
  coloured or hidden. A change that cannot be saved safely now says so.

## 0.27.1 - 2026-12-30

- **"Last refreshed" is beside the Refresh button again.** The Cost | Tokens switch
  stood between them; it is now to the right of Refresh.

## 0.27.0 - 2026-12-30

- **One Cost | Tokens switch for every chart**, in the top bar. It was on two charts
  only; now daily spend, the ranking by model and the charts by project and by agent
  count tokens too. It stays as you move between pages, and each launch opens on Cost.
- **Hover a score card to see what its figure counts.** The info icons on the cards are
  gone, the explanations are shorter, and the icons no longer change colour.

## 0.26.17 - 2026-12-29

- **The keyboard stays where it was when a page is built again**: new data arriving
  rebuilt the page and sent it to the top of the window.
  Moving by Tab now carries on from the same button.

## 0.26.16 - 2026-12-28

- **No figure is cut off in a narrower window.** On All agents, the top card lost the
  last agent's amount when the sidebar was open. Its large totals, the shares beside
  the project rings, the facts on each project card and some card titles were cut too.
  They now move to a line of their own when there is no room beside them.

## 0.26.15 - 2026-12-28

- **The page goes straight to its new width when the sidebar opens or closes.** It was
  pushed past the window's edge first, and squeezed back when the sidebar stopped.
- **The folded sidebar is narrower**, the same width as in Data Usage and Screen Time.

## 0.26.14 - 2026-12-28

- **The open sidebar is narrower**, the same width as in Data Usage and Screen Time,
  which leaves the page more room. Its icons no longer shift while it opens or closes.

## 0.26.13 - 2026-12-27

- **The top bar is the one every app now shares.** Refresh has the two sync arrows,
  which turn while it reads, the bar is a little lower, and in a narrow window
  "Last refreshed" moves to a row of its own instead of being cut off.

## 0.26.12 - 2026-12-27

- **The line above the footer shows in the light theme.** It was drawn in almost
  the same grey as the page.

## 0.26.11 - 2026-12-27

- **Show all projects opens in place.** It used to redraw the whole page, which
  went blank for a moment. Hidden projects now open right under the button, and
  nothing else on the page moves. List and Grid switch without the flash too.

## 0.26.10 - 2026-12-27

- **Hidden projects stay together at the bottom.** Show all projects used to
  mix them in with the rest by spend. They now come after every other project,
  in the list and the grid, whatever the sort.

## 0.26.9 - 2026-12-27

- **An update that fails leaves the version you had**, and starts it again if it
  was running. The
  installer used to remove it before copying the new one, so a full disk or a
  file in use could leave no app at all. The same goes for a setup that
  is cancelled partway.

## 0.26.8 - 2026-12-27

- **Opening the window right after closing it always works.** Sometimes nothing
  opened, and a hidden copy of the app stayed running until it was ended by hand.

## 0.26.7 - 2026-12-26

- **Drop-downs open under their button, and nothing moves.** Opening a range or sort list used
  to shrink the button to its arrow, jump it to the right and stretch what was
  beside it, with the list on top. The button now keeps its size.

## 0.26.6 - 2026-12-26

- **Drop-down lists show what you are pointing at.** In the range, sort and merge lists, the shade
  under the pointer was barely visible, most of all in the light theme. It is
  now as clear as in the menus, and the mark beside the chosen row wears the
  app's own colour instead of Windows'.

## 0.26.5 - 2026-12-26

- **The theme and settings buttons no longer turn black in the light theme.**
  After switching from dark to light, they kept the dark theme's hover shade
  until the app was restarted (since 0.26.4), and the other way round.

## 0.26.4 - 2026-12-26

- **Hovers are easy to see.** The shade under the pointer on table rows, tabs,
  menus, legends and buttons was almost the same as its background, in both
  themes. It now stands out on every one, and faint text on a hovered row turns
  a step brighter so it stays readable.

## 0.26.3 - 2026-12-26

- **The .NET inside the app is up to date.** It moves from 10.0.12 to 10.0.16,
  which brings Microsoft's security fixes since September. Nothing else
  changed.

## 0.26.2 - 2026-12-26

- **Codex's older sessions are read again.** Codex compresses a session it has
  not touched for a week, and the app did not know those files. Days already
  in its history kept their numbers, but session counts, Peak hour, Peak
  tokens and Longest chat left those sessions out, and a first install missed
  their days altogether.
- **Codex refreshes read only what changed**, as Claude Code's and
  Antigravity's do.

## 0.26.1 - 2026-12-26

- **Much faster refresh.** Only the Claude Code and Antigravity transcripts
  that changed are read again. On a large history, a refresh with nothing
  changed is over six times faster, and a full read needs about 40% less
  memory. The first read after an update still covers everything. The numbers
  are the same.
- **A smaller app.** About 160 MB installed instead of 200, with a smaller
  download.

## 0.26.0 - 2026-12-23

- **The ⋯ menu on a project's own page.** Change colour, Rename, Merge into,
  Unmerge, Hide and the logo options are now at the top right of the project's
  page too, not only on its card. Merging a project from its page opens the
  one it was merged into, and a hidden project says so beside its name.

## 0.25.0 - 2026-12-22

- **Prices with dates.** When a vendor changes a price, each day is now
  counted at the price in force on it, so a new price no longer re-prices your
  past. Model prices shows today's rate, with the earlier and coming ones
  under the table. A price you set yourself still applies to every day.
- **New prices.** GPT-5.6 Sol is $5 input, $0.50 cached and $30 output from
  2026-11-22, when its promotion ended; Gemini 4 Argon doubled on 2026-12-01.
  Usage of either since then was counted too low, and its total goes up.
  Gemini 3.7 Flash doubles on 2027-01-01, already on the card.

## 0.24.2 - 2026-12-22

- **The loading screen matches the page again.** All agents was missing its
  Daily spend by agent card, so everything under it jumped when the numbers
  arrived. Project cards no longer vanish while loading in the light theme,
  and a red badge, some filter text and a menu arrow no longer show through.

## 0.24.1 - 2026-12-22

- **Sidebar icons appear together.** Antigravity's could show up to a second
  before the other three when the window opened.

## 0.24.0 - 2026-12-18

- **Opens on All agents.** The window starts on the combined view.
- **Type your own values.** Day boundary is this PC's time zone or **Set
  manually…**, where you type the offset; Idle cutoff and Projects in each
  ring keep their presets and add **Custom…**. A typed value then shows in
  its list.

## 0.23.0 - 2026-12-18

- **Settings in the menu.** The Settings window is gone: the first day of
  the week, the day boundary, the idle cutoff, how many projects each ring
  names, the theme (Windows setting included) and the keyboard shortcuts are
  submenus of the Settings menu. Every item in it has an icon.
- **Project cards in their colour.** Each project card is washed with its
  ring colour instead of a bar down its edge, in both views.
- **Four a row.** The Projects grid holds four projects a row.
- **The Settings button has a border**, like the theme button beside it.

## 0.22.0 - 2026-12-18

- **Theme in one click.** A sun or moon button beside Settings switches
  between dark and light. Refresh, a divider, the theme button and Settings
  now sit in that order at the right of the top bar.
- **Settings dialog.** Settings… sets the first day of the week, the day
  boundary (or this PC's time zone), the idle cutoff and how many projects
  each ring names, which before meant editing settings.json, and lists the
  keyboard shortcuts.
- **Projects as a grid.** A List | Grid switch beside the sort menu,
  remembered. Each card has its ring colour down its left edge and a thicker
  model bar.
- **The two rings point together.** Pointing at a project in Share of spend
  or Share of tokens lights it up in both.
- **The project stays named.** On a project's page its name follows the
  Projects tab in the top bar.
- **Keys.** Ctrl+F jumps to the project filter, and a click elsewhere lets go
  of it. Alt+1 to Alt+4 switch agents.
- **The hand cursor** over everything that opens or does something; text you
  can select keeps the text cursor.
- **Week-on-week in green when it went up.** The trend over Daily activity is
  green for more and red for less, in spend and tokens alike.

## 0.21.0 - 2026-12-18

- **Find a project.** The Projects page has a filter box (press **/** to jump
  to it) and a sort menu: spend, tokens, runtime, active days or name.
- **Names open their project.** The overview's Largest project, and the
  Longest chat and Peak tokens cards, open the project they name.
- **Go to Model prices.** The unpriced-model notice links straight to the
  table that sets a price, from the overview or a project's page.
- **Alt+Left goes back**, as Backspace does.
- **Cost | Tokens on the full heat map.** Expand keeps the switch, so the full
  history can change measure without going back.
- **Fixes.** Top model no longer cuts a long name off mid-letter ("GPT-5.6
  So"): it shrinks to fit and shows the full name on hover. Long project names
  and folders end in an ellipsis instead of running under the figures. A
  hidden project's brighter edge no longer disappears after the pointer
  passes over it. Daily spend by model's columns have rounded tops like the
  other column charts. No total changes.

## 0.20.1 - 2026-12-18

- **Whole numbers on the token axis.** Daily tokens by model labels its axis
  400M, 300M, 200M rather than 400.00M; a tick that is not whole, such as
  2.5M, keeps the digits it needs. No total changes.

## 0.20.0 - 2026-12-16

- **Cost | Tokens switches.** Daily activity and Daily spend by model are one
  card each again, with a switch in the corner that shows tokens instead of
  spend, on the overview and on each project's page. Cost comes first each
  time. The switch redraws only its own card, and the by-model range stays
  as it was. Expand on the heat map opens the full history in the measure
  shown.
- **By model moved up.** Daily spend by model now follows the heat map, before
  By day of week and By time of day. No total changes.

## 0.19.0 - 2026-12-15

- **Share of tokens.** The Projects page shows a second ring beside Share of
  spend, ranking projects by tokens. The two often disagree: cached prompts are
  most of the tokens at a tenth of the price. Each project keeps its colour in
  both. No total changes.

## 0.18.1 - 2026-12-15

- **Cost by model leaves out the crumbs.** A model under 0.1% of an agent's
  spend no longer gets a bar, on the overview or a project's page; Token
  detail by model still lists it. No total changes.

## 0.18.0 - 2026-12-15

- **Daily token activity.** A second heat map under Daily activity, on the
  overview and on each project's page, counts tokens instead of spend. Rates
  keep falling, so the spend heat map makes later days look quieter than they
  were; this one shows how much was actually done. Its Expand opens the full
  history in tokens. No total changes.

## 0.17.2 - 2026-12-14

- **Antigravity: one band per Gemini model.** Antigravity began logging
  Gemini 4 Hydrogen under a second id, so it showed as two models. An id
  that only adds an effort level (High, XHigh, ...) now counts as its model,
  on days already archived too. No total changes.

## 0.17.1 - 2026-12-06

- **By day of week draws with one recorded day per weekday** (it needed two),
  so its 7-day range compares the last seven days instead of showing a note.

## 0.17.0 - 2026-12-05

- **By time of day.** A new chart beside By day of week shows the average
  runtime in each four-hour block of the day (00, 04, ... 20), so you can see
  which hours you work most. The two now sit side by side at half width, on
  the overview and on each project's page, each with its own range menu.
- **Runtime is now kept by hour** in the archive, so By time of day covers
  days whose transcripts are later deleted. Days archived before this
  version have no hours: By time of day leaves them out rather than counting
  them as quiet. No total changes.

## 0.16.1 - 2026-12-05

- **By day of week reads as columns.** The chart is taller and its bars are
  narrower, instead of seven wide, squat blocks across the row.

## 0.16.0 - 2026-12-05

- **By day of week.** A new chart after the heat map, on the overview and on
  each project's page, shows the average runtime of each day of the week, so
  you can see which days you work most. Each column averages that weekday's
  days in the range, quiet days included; hover it for the total and how many
  days it rests on. Its range menu offers the last 30 days, the last 90 or
  every day; a project page opens on every day. The week starts on the day
  set by `weekStartsOn`, as the heat map does.

## 0.15.0 - 2026-12-05

The app now follows the Onyx design system, which the author's other apps
share.

- **One type scale.** Every piece of text is set in one of Onyx's sizes, so
  card figures are larger and small print is no smaller than 13px. The
  headline figure shrinks to fit its column on a narrow window instead of
  being cut, and has lost its glow.
- **Charts are Onyx's.** Daily combined spend, Cost by model, Daily spend by
  project and by agent, Share of spend and the heat map are drawn by Onyx's
  shared chart code: the same tooltip, axes and hover everywhere.
- **Above trend is rarer and never red.** A day is marked when its spend is
  over 3.5 times the average of the days shown, with a dot in the line's own
  colour; the panel says how many days that is. Claude Code's dots were red.
- **The expanded heat map starts on your first day with usage**, not on the
  first of that month, and each six-month block shows its dates and total.
- **Dates and times.** Chart axes read "19 Aug", tooltips "Wednesday, 19
  August 2026", the day column of a project's daily table `2026-08-19`, and
  times are 24-hour (Peak hour "15:00", "Last refreshed 21:45").
- **Loading shows the page itself** in grey shapes while the transcripts are
  read, so nothing jumps when the numbers land.
- **Wider pages.** The content is up to 1,480px wide, Onyx's width.
- **The tray menu** follows Onyx's standard order, "Start at login" before
  the refresh toggle, and the toggle reads "Refresh when new data lands", as
  in the author's other tray apps.
- **Less text.** Subtitles that repeated what a chart shows are gone; the
  footer reads "Local only · no telemetry, no outbound requests" and the
  copyright.
- **Light theme.** The title bar and top bar take Onyx's near-white bar over
  the grey page.
