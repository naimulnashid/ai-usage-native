# Project site

The one-page site for people who find the repository: what the app does, all
17 of its charts drawn live, how it works, and how to install it.
Built on the **Onyx** design system.

| | |
|---|---|
| Built with | [Astro](https://astro.build) 7, static output; Geist from Fontsource, self-hosted |
| Design | Onyx tokens in `src/styles/onyx.css`, copied unchanged from the Onyx repo: refresh it there, never edit it here |
| Light theme | Onyx's own: a grey page (`#e6e6ea`) behind white cards. The owner chose that grey here on 2026-10-28, and it has been Onyx's light canvas since; the site's overrides of it were removed on 2026-12-05 |
| Width | Onyx's `content-max` (1480px, gutters included), as in the app's own design system; it was 1180px until 2026-12-22 (owner) |
| Accent | **Claude Code's terracotta, Codex's green and Antigravity's blue, by the owner's choice (2026-10-21)**: Onyx gives a multi-source product one accent per source, as the app does. `data-agent` on `<html>` or a section picks the family (`src/styles/global.css`) |
| Icons | Lucide 1.61.0 shapes inlined in `src/components/Icon.astro`; no icon library ships |
| Charts | `src/scripts/charts.js`: drawn from a fixed seed, so the same on every load and nobody's usage. Colours, rates and rules follow the app's (`src/UsageCore/View/ModelColors.cs`, `Providers.cs`, `Pricing/*.json`, `src/UsageApp/Charting/`) |
| Tour film | `src/components/Tour.astro` plays `src/assets/tour/` (1080p, captions, poster). Self-hosted, so the CSP stays closed to third parties; only the poster loads until it is played |
| Screenshots | Imported from `docs/screenshots/` (`scripts\Capture-Readme.ps1`); Astro resizes them, crops the first screen of each, and serves the dark or light one by theme |

The windows at the top are the four overviews, switched by agent and opening on
All agents as the app does; only the two on show load until the visitor reaches
for the switcher (`src/components/Hero.astro`).

The switcher is the page's only one: it drives the chart gallery too, and stays
under the header until the charts end; `?agent=claude`, `codex` or `antigravity`
opens the page on that agent. Text is set in Onyx's type styles (`--fs-*`), the
two display sizes of the headings aside, and each chart is drawn at its card's
real width so its labels are too.

Cost | Tokens stands at the right of the same bar while the charts are on screen:
one switch for every chart that can count either, as in the app's top bar.

## Build and preview

Needs Node.js 22.12 or newer (Astro's `engines`). From `site\`:

```bash
npm ci
npm run build
npm run preview
```

`npm run build` writes `dist/` (git-ignored) and then runs
`scripts/check-csp.mjs`, which fails if the page holds an inline script the
Content-Security-Policy does not allow (below). `npm run preview` serves
`dist/` at http://localhost:4321.

`overrides` in `package.json` holds `css-select` at 7.0.0 and `css-what` at
8.1.0, which clears the security advisories on them and on `domutils`. They come
in through Astro's `svgo`, which still asked for older ones on 2026-12-26; drop
the overrides once it asks for these or newer.

## Deploying on Vercel

Root Directory `site`; everything else is in `vercel.json`: the Astro build,
the security headers and when to build at all.

- **CSP.** Scripts load only from the site itself, plus the one inline theme
  snippet in `src/layouts/Base.astro` (it must run before first paint), allowed
  by its hash. Edit that snippet and the build prints the new hash to put in
  `vercel.json`. Astro is told never to inline anything else
  (`assetsInlineLimit: 0`). Styles allow `'unsafe-inline'`: the charts colour
  their shapes through style attributes.
- **A push builds only when the site could have changed**: something under
  `site/`, `docs/screenshots/`, `src/UsageApp/Assets/AgentMarks/`, `src/UsageCli/DemoLogos/` (the demo projects' logos), `Directory.Build.props` (the footer's version) or the social
  card differs from the last successful deployment (`ignoreCommand`; exit 0
  skips). With no previous deployment it builds. Any other folder the site
  starts reading from must be added to that list.
- Link previews use the repository's social card (`.github/social-preview.png`),
  with absolute URLs from `VERCEL_PROJECT_PRODUCTION_URL`.
