/*
  The live chart gallery (Charts.astro). Moved here from the plain-HTML site
  on 2026-10-21; the drawing code is unchanged.

  Every chart is generated from a fixed seed: identical on every load, and
  nobody's usage. Colours, rates and rules (model shades, spike threshold,
  heat ramps, top-eight-plus-Other, top-nine-plus-Others) follow the app's
  own src/UsageCore/View/ModelColors.cs, Providers.cs, Pricing/*.json and
  src/UsageApp/Charting/*.cs.
*/

/* ------------------------------------------------------------------ theme */

/* The page's theme: the visitor's choice (data-theme, set by ThemeToggle.astro),
   else the system's. Chart colours are read from it on every draw. */
const isLight = () => {
  const chosen = document.documentElement.dataset.theme;
  return chosen ? chosen === 'light' : matchMedia('(prefers-color-scheme: light)').matches;
};

/* ------------------------------------------------------------------ format */

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
const MONTHS_LONG = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const WEEKDAYS_LONG = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
/** The app's worded dates: "19 Aug" on an axis, "Wednesday, 19 August 2026" in a tooltip. */
const fmtDay = (d) => `${d.getUTCDate()} ${MONTHS[d.getUTCMonth()]}`;
const fmtDayLong = (d) => `${WEEKDAYS_LONG[d.getUTCDay()]}, ${d.getUTCDate()} ${MONTHS_LONG[d.getUTCMonth()]} ${d.getUTCFullYear()}`;

function usd(v) {
  if (v >= 1000) return '$' + v.toLocaleString('en-US', { maximumFractionDigits: 0 });
  return '$' + v.toFixed(2);
}
function tokens(v) {
  if (v >= 1e9) return (v / 1e9).toFixed(2) + 'B';
  if (v >= 1e6) return (v / 1e6).toFixed(2) + 'M';
  if (v >= 1e3) return (v / 1e3).toFixed(1) + 'K';
  return String(Math.round(v));
}
const count = (v) => Math.round(v).toLocaleString('en-US');
function duration(sec) {
  const h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60);
  if (h === 0) return `${m}m`;
  return `${h}h ${m}m`;
}
/** 24-hour, as everywhere: 15 is "15:00". */
function hour(h) {
  return `${String(h).padStart(2, '0')}:00`;
}
const pct = (x) => `${(x * 100).toFixed(1)}%`;
const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const initials = (name) => name.split(/\s+/).map((w) => w[0]).join('').slice(0, 2).toUpperCase();

/*
  The demo projects' invented logos: the files `aiusage demo-data` writes for
  the app's screenshots. Each tile's colour is inside the band the app fits a
  logo's colour to (ProjectColors.FitForCharts), so it is the project's colour
  here as it is in the app.
*/
const LOGO_FILES = import.meta.glob('../../../src/UsageCli/DemoLogos/*.svg', { eager: true, query: '?raw', import: 'default' });
const LOGOS = Object.fromEntries(Object.entries(LOGO_FILES).map(([path, svg]) => [
  path.split('/').pop().replace(/\.svg$/, ''),
  { src: `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`, color: svg.match(/fill="(#[0-9A-Fa-f]{6})"/)[1].toUpperCase() },
]));
/** A project's logo, else its initials, as the app falls back. */
const logo = (name, cls = 'logo') => (LOGOS[name]
  ? `<img class="${cls} logo-img" src="${LOGOS[name].src}" alt="">`
  : `<span class="${cls}">${initials(name)}</span>`);

/* ------------------------------------------------------------------ data */

function mulberry32(seed) {
  return function () {
    seed |= 0; seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const DAY_MS = 86400000;
const END = new Date(Date.UTC(2026, 11, 22)); // 2026-12-22, the screenshots' last day
const DAYS = 300;

/** The fallback project palette (ProjectColors.cs), handed out in report order. */
const PROJECT_COLORS = ['#3B82F6', '#D946EF', '#0D9488', '#D97706', '#8B5CF6', '#DB2777', '#0891B2', '#65A30D', '#6366F1', '#E11D48', '#C38504', '#7C3AED'];

/*
  Three invented agents. Models are listed dearest first; each has its dark
  shade and the light theme's twin (ModelColors.LightPalettes). Rates are the
  built-in cards', USD per million tokens. `writes` is the app's
  HasCacheWrites: only Claude Code logs cache writes; the other two log
  reasoning instead. `longNote` states a long-prompt tier under Model prices.
  `changes` are a model's later rates, each from a day on.
*/
const AGENTS = {
  claude: {
    label: 'Claude Code', accent: { dark: '#D97757', light: '#BA4D2A' }, costLabel: 'Total estimated spend', noun: 'messages', Noun: 'Messages', sub: 'subagent',
    writes: true, preview: 'claude-preview-1',
    seed: 20261014,
    models: [
      { id: 'fable-5', dark: '#A14324', light: '#712E19', w: 0.14, rate: { input: 10, w5: 12.5, w1: 20, read: 1, output: 50 } },
      { id: 'opus-5', dark: '#D0562F', light: '#963E21', w: 0.46, rate: { input: 5, w5: 6.25, w1: 10, read: 0.5, output: 25 } },
      { id: 'opus-4-8', dark: '#D97757', light: '#AD4727', w: 0.18, rate: { input: 5, w5: 6.25, w1: 10, read: 0.5, output: 25 } },
      { id: 'sonnet-5', dark: '#E7A893', light: '#D56845', w: 0.22, rate: { input: 2, w5: 2.5, w1: 4, read: 0.2, output: 10 } },
    ],
    projects: [['Recipe Box', 34], ['Weather Widget', 22], ['Invoice Tool', 18], ['Bird Log', 12], ['Chess Clock', 8], ['Tide Table', 6],
      ['Habit Grid', 4], ['Plant Water', 3], ['Sudoku Solver', 2], ['Dice Roller', 1.5], ['Color Picker', 1]],
    ramp: {
      dark: ['#161318', '#9D4224', '#BE4F2B', '#D3603B', '#D97757', '#E39981'],
      light: ['#D9DDE4', '#D97554', '#CF552E', '#AF4827', '#933C21', '#75301A'],
    },
    swatches: {
      dark: ['#A14324', '#AE4827', '#BA4D2A', '#C5512C', '#D0562F', '#D56743', '#D97757', '#DF8B70', '#E19278', '#E39981', '#E7A893', '#EDC0B1'],
      light: ['#712E19', '#79321B', '#82361D', '#8C3A1F', '#963E21', '#A14224', '#AD4727', '#B94C29', '#C6512C', '#D25A33', '#D56845', '#D97657'],
    },
    scale: 1,
  },
  codex: {
    label: 'Codex', accent: { dark: '#10A37F', light: '#0C7F63' }, costLabel: 'Total estimated spend', noun: 'requests', Noun: 'Requests', sub: 'auto-review',
    writes: false, preview: 'gpt-preview-1',
    longNote: 'On GPT-5.6 Sol and GPT-6.1 Sol, a request whose prompt is over 272K tokens is billed at 2x input and cache and 1.5x output, for the whole request.',
    seed: 20261015,
    models: [
      { id: 'gpt-5.6-sol', dark: '#0B6D55', light: '#074B3B', w: 0.58, rate: { input: 4, read: 0.4, output: 20 }, changes: [{ from: '2026-11-22', input: 5, read: 0.5, output: 30 }], long: true },
      { id: 'codex-auto-review', dark: '#13C69A', light: '#0D8164', w: 0.12, rate: { input: 1.75, read: 0.175, output: 14 }, alias: 'gpt-5.3-codex' },
      { id: 'gpt-6.1-sol', dark: '#3FD2AC', light: '#0E8C6D', w: 0.30, rate: { input: 2, read: 0.1, output: 10 }, long: true },
    ],
    projects: [['Recipe Box', 48], ['Label Printer', 30], ['Bird Log', 14], ['Tide Table', 8]],
    ramp: {
      dark: ['#131817', '#0A6B53', '#0D8165', '#0E9372', '#10A37F', '#13C197'],
      light: ['#D7DEE0', '#10A37F', '#0E8D6D', '#0C765C', '#0A624D', '#084F3E'],
    },
    swatches: {
      dark: ['#0B6D55', '#0C7A5F', '#0E8A6C', '#0F9674', '#10A37F', '#12B48C', '#13C69A', '#3FD2AC', '#6CDDBF', '#98E8D3'],
      light: ['#074B3B', '#085340', '#095B47', '#0A624D', '#0B6C54', '#0C755C', '#0D8164', '#0E8C6D', '#0F9876', '#10A580'],
    },
    scale: 0.55,
  },
  antigravity: {
    label: 'Antigravity', accent: { dark: '#4285F4', light: '#1A57BC' }, costLabel: 'Total estimated spend', noun: 'requests', Noun: 'Requests', sub: 'subagent',
    writes: false, preview: 'gemini-preview-1',
    longNote: 'On Gemini 3.1 Pro, a request whose prompt is over 200K tokens is billed at 2x input and cache and 1.5x output, for the whole request.',
    seed: 20261016,
    models: [
      { id: 'Claude Opus 5.5 (High)', dark: '#0C58D4', light: '#0F326B', w: 0.10, rate: { input: 4, read: 0.2, output: 20 }, alias: 'claude-opus-5-5', noThinking: true },
      { id: 'Gemini 3.1 Pro', dark: '#2170F2', light: '#144494', w: 0.34, rate: { input: 2, read: 0.2, output: 12 }, long: true },
      { id: 'Gemini 4 Argon (trial)', dark: '#5B95F5', light: '#1851AF', w: 0.26, rate: { input: 2, read: 0.1, output: 10 }, changes: [{ from: '2026-12-01', input: 4, read: 0.2, output: 20 }], alias: 'gemini-4-argon' },
      { id: 'Gemini 3.7 Flash', dark: '#8BB4F8', light: '#1C5DCA', w: 0.30, rate: { input: 0.75, read: 0.075, output: 3.75 }, changes: [{ from: '2027-01-01', input: 1.5, read: 0.15, output: 7.5 }] },
    ],
    projects: [['Weather Widget', 52], ['Tide Table', 30], ['Bird Log', 18]],
    ramp: {
      dark: ['#13151A', '#163F83', '#1C50A6', '#2261C9', '#4285F4', '#6A9FF6'],
      light: ['#D7DCE4', '#558CE7', '#286EE1', '#1A57BC', '#144494', '#103470'],
    },
    swatches: {
      dark: ['#0C58D4', '#0D5DE3', '#0E63F1', '#2170F2', '#4285F4', '#5B95F5', '#73A5F7', '#8BB4F8', '#A3C4FA', '#BCD3FB'],
      light: ['#0F326B', '#113879', '#133E86', '#144494', '#164BA1', '#1851AF', '#1A57BC', '#1C5DCA', '#1E64D7', '#246BE1'],
    },
    scale: 0.4,
  },
};

const modelColor = (m) => (isLight() ? m.light : m.dark);

function cell() {
  return { msgs: 0, input: 0, output: 0, read: 0, w5: 0, w1: 0, reasoning: 0, cost: 0, runtime: 0 };
}
const totalTokens = (c) => c.input + c.output + c.read + c.w5 + c.w1;

function add(a, b) {
  for (const k of Object.keys(a)) a[k] += b[k];
  return a;
}

/** A model's rate on a day: its first, then the latest change by then, as the app's GetRate. */
const rateOn = (m, date) => (m.changes ?? []).reduce((r, { from, ...rate }) => (from <= date.toISOString().slice(0, 10) ? { ...r, ...rate } : r), m.rate);

function costOf(m, c, date) {
  const r = rateOn(m, date);
  return (c.input * r.input + c.output * r.output + c.read * r.read + c.w5 * (r.w5 ?? 0) + c.w1 * (r.w1 ?? 0)) / 1e6;
}

function build(key) {
  const cfg = AGENTS[key];
  const rnd = mulberry32(cfg.seed);
  const days = [];
  const hours = new Array(24).fill(0);
  const projectTotals = new Map(cfg.projects.map(([name]) => [name, { name, cost: 0, tokens: 0, runtime: 0, msgs: 0, days: 0, perModel: cfg.models.map(() => cell()) }]));
  const weightSum = cfg.projects.reduce((s, [, w]) => s + w, 0);
  const pickProject = () => {
    let r = rnd() * weightSum;
    for (const [name, w] of cfg.projects) { r -= w; if (r <= 0) return name; }
    return cfg.projects[0][0];
  };

  for (let i = 0; i < DAYS; i++) {
    const date = new Date(END.getTime() - (DAYS - 1 - i) * DAY_MS);
    const p = 0.12 + 0.55 * (i / DAYS);
    const day = { date, combined: cell(), perModel: cfg.models.map(() => cell()), projects: new Map(), projectTokens: new Map(), runtimeByHour: new Array(24).fill(0) };
    // The last few days are always active, so today has a figure for the tray.
    if (rnd() < p || i >= DAYS - 3) {
      let msgs = (8 + rnd() * 55) * cfg.scale * (rnd() < 0.08 ? 2.6 : 1);
      // A few projects a day, the first taking most of it.
      const names = [pickProject()];
      if (rnd() < 0.55) names.push(pickProject());
      if (rnd() < 0.25) names.push(pickProject());
      const shares = names.map((_, k) => (k === 0 ? 1.6 : 0.4 + rnd() * 0.6));
      const shareSum = shares.reduce((s, v) => s + v, 0);
      names.forEach((name, k) => {
        const pm = msgs * (shares[k] / shareSum);
        const proj = projectTotals.get(name);
        let projCost = 0, projTokens = 0;
        cfg.models.forEach((m, mi) => {
          const n = Math.round(pm * m.w * (0.3 + rnd() * 1.4));
          if (n <= 0) return;
          const c = cell();
          c.msgs = n;
          if (cfg.writes) {
            c.input = n * (8 + rnd() * 20);
            c.output = n * (900 + rnd() * 2200);
            c.read = n * (35000 + rnd() * 60000);
            c.w5 = n * (2000 + rnd() * 3500);
            c.w1 = n * (rnd() < 0.3 ? 200 + rnd() * 900 : 0);
          } else {
            c.input = n * (1500 + rnd() * 4000);
            c.output = n * (800 + rnd() * 1800);
            // Antigravity logs no thinking for its Claude model.
            c.reasoning = m.noThinking ? 0 : c.output * (0.3 + rnd() * 0.3);
            c.read = n * (40000 + rnd() * 70000);
          }
          for (const f of ['input', 'output', 'read', 'w5', 'w1', 'reasoning']) c[f] = Math.round(c[f]);
          c.cost = costOf(m, c, date);
          c.runtime = n * (25 + rnd() * 45);
          add(day.perModel[mi], c);
          add(proj.perModel[mi], c);
          add(day.combined, c);
          projCost += c.cost; projTokens += totalTokens(c);
          proj.tokens += totalTokens(c);
          proj.runtime += c.runtime;
          proj.msgs += c.msgs;
        });
        proj.cost += projCost;
        proj.days += 1;
        day.projects.set(name, (day.projects.get(name) ?? 0) + projCost);
        day.projectTokens.set(name, (day.projectTokens.get(name) ?? 0) + projTokens);
      });
      const peak = Math.floor(9 + rnd() * 14) % 24;
      hours[peak] += day.combined.msgs * 0.4;
      hours[(peak + 1) % 24] += day.combined.msgs * 0.3;
      hours[(peak + 23) % 24] += day.combined.msgs * 0.3;
      // The day's runtime around its peak hour; the shares add up to 1.
      [0.1, 0.15, 0.2, 0.25, 0.2, 0.1].forEach((share, k) => { day.runtimeByHour[(peak + 21 + k) % 24] += day.combined.runtime * share; });
    }
    days.push(day);
  }

  const projects = [...projectTotals.values()].filter((p) => p.cost > 0).sort((a, b) => b.cost - a.cost);
  // A logo's colour first, then the fallbacks in report order, as in the app.
  let fallback = 0;
  projects.forEach((p) => { p.color = LOGOS[p.name]?.color ?? PROJECT_COLORS[fallback++ % PROJECT_COLORS.length]; });
  const report = summarise(cfg, key, days, projects, hours);
  return {
    ...report,
    longestChat: 3600 + rnd() * 5400,
    peakTokens: Math.max(...report.days.map((d) => totalTokens(d.combined))) * 0.45,
  };
}

/** What follows from the days alone, for one agent or all of them. */
function summarise(cfg, key, days, projects, hours) {
  const firstActive = days.findIndex((d) => d.combined.msgs > 0);
  const recorded = days.slice(firstActive);
  const combined = recorded.reduce((a, d) => add(a, { ...d.combined }), cell());
  const perModel = cfg.models.map((_, mi) => recorded.reduce((a, d) => add(a, { ...d.perModel[mi] }), cell()));
  // Streaks, ending today.
  let current = 0, longest = 0, run = 0;
  recorded.forEach((d) => { run = d.combined.msgs > 0 ? run + 1 : 0; longest = Math.max(longest, run); });
  for (let i = days.length - 1; i >= 0 && days[i].combined.msgs > 0; i--) current++;

  const sessions = Math.round(combined.msgs / 16);
  return {
    cfg, key, days: recorded, all: days, combined, perModel, projects, hours,
    activeDays: recorded.filter((d) => d.combined.msgs > 0).length,
    sessions, subagents: Math.round(sessions * 0.2),
    current, longest,
    peakHour: hours.indexOf(Math.max(...hours)),
  };
}

/**
 * All agents: the three added up day by day, a project used from several counted
 * once, as the app's ReportMerge does. Its models keep their own agents' colours.
 */
function combine(parts) {
  const models = parts.flatMap((d, p) => d.cfg.models.map((m, i) => ({ m, p, i })))
    .sort((a, b) => rateOn(b.m, END).output - rateOn(a.m, END).output);
  const cfg = {
    label: 'All agents', costLabel: 'Estimated spend at API rates', noun: 'requests', Noun: 'Requests', sub: 'subagent',
    writes: true, both: true, models: models.map(({ m, p }) => ({ ...m, noReasoning: parts[p].cfg.writes })),
    ramp: {
      dark: ['#151419', '#4A3394', '#5C40B8', '#7356DD', '#9479F0', '#AE98F5'],
      light: ['#DBDAE4', '#9479F0', '#7A5BE6', '#6340D4', '#4F30AE', '#3D2588'],
    },
  };
  const days = parts[0].all.map(({ date }, n) => {
    const each = parts.map((d) => d.all[n]);
    const merged = (field) => {
      const sums = new Map();
      each.forEach((x) => x[field].forEach((v, name) => sums.set(name, (sums.get(name) ?? 0) + v)));
      return sums;
    };
    return {
      date, projects: merged('projects'), projectTokens: merged('projectTokens'),
      combined: each.reduce((a, x) => add(a, x.combined), cell()),
      perModel: models.map(({ p, i }) => each[p].perModel[i]),
      runtimeByHour: each[0].runtimeByHour.map((_, h) => each.reduce((s, x) => s + x.runtimeByHour[h], 0)),
    };
  });
  const names = [...new Set(parts.flatMap((d) => d.projects.map((p) => p.name)))];
  const projects = names.map((name) => {
    const own = parts.map((d) => d.projects.find((p) => p.name === name));
    const sum = (field) => own.reduce((s, p) => s + (p?.[field] ?? 0), 0);
    return {
      name, color: own.find(Boolean).color, cost: sum('cost'), tokens: sum('tokens'), runtime: sum('runtime'), msgs: sum('msgs'),
      days: days.filter((x) => x.projects.has(name)).length,
      perModel: models.map(({ p, i }) => own[p]?.perModel[i] ?? cell()),
    };
  }).sort((a, b) => b.cost - a.cost);
  const hours = parts[0].hours.map((_, h) => parts.reduce((s, d) => s + d.hours[h], 0));
  return {
    ...summarise(cfg, 'combined', days, projects, hours),
    longestChat: Math.max(...parts.map((d) => d.longestChat)),
    peakTokens: Math.max(...parts.map((d) => d.peakTokens)),
  };
}

const DATA = Object.fromEntries(Object.keys(AGENTS).map((k) => [k, build(k)]));
DATA.combined = combine(Object.keys(AGENTS).map((k) => DATA[k]));
/** The three agents' own reports, without the one that adds them up. */
const EACH = Object.keys(AGENTS).map((k) => [k, DATA[k]]);
/** The switcher at the top of the page (Hero.astro) says which; it has run by now. */
let agent = document.getElementById('hero').dataset.front;

/** A chart is drawn at its card's real width, so one unit is one pixel and its text is the size the style says. */
const widthOf = (id, least = 640) => Math.max(least, document.getElementById(id).clientWidth);

/* ------------------------------------------------------------------ helpers */

/** Round axis ticks from zero to at least max, five of them, like the app's NiceTicks. */
function niceTicks(max) {
  if (max <= 0) return [0, 1, 2, 3, 4];
  const raw = max / 4;
  const p = 10 ** Math.floor(Math.log10(raw));
  let step = 10 * p;
  for (const m of [1, 2, 2.5, 3, 5, 10]) if (m * p >= raw) { step = m * p; break; }
  return [0, 1, 2, 3, 4].map((i) => i * step);
}

function yAxis(ticks, x0, x1, y, fmt) {
  return ticks.map((v) => `<line x1="${x0}" x2="${x1}" y1="${y(v)}" y2="${y(v)}" stroke="var(--chart-grid)"/>`
    + `<text x="${x0 - 8}" y="${y(v) + 5}" text-anchor="end">${esc(fmt(v))}</text>`).join('');
}

/** Monotone cubic (Fritsch-Carlson): a curve that never overshoots the data. */
function curve(pts, move = true) {
  const n = pts.length;
  if (n < 2) return n ? `${move ? 'M' : 'L'}${pts[0][0]},${pts[0][1]}` : '';
  const dx = [], m = [], t = [];
  for (let i = 0; i < n - 1; i++) { dx[i] = pts[i + 1][0] - pts[i][0]; m[i] = (pts[i + 1][1] - pts[i][1]) / dx[i]; }
  t[0] = m[0]; t[n - 1] = m[n - 2];
  for (let i = 1; i < n - 1; i++) t[i] = m[i - 1] * m[i] <= 0 ? 0 : (m[i - 1] + m[i]) / 2;
  for (let i = 0; i < n - 1; i++) {
    if (m[i] === 0) { t[i] = 0; t[i + 1] = 0; continue; }
    const a = t[i] / m[i], b = t[i + 1] / m[i], h = a * a + b * b;
    if (h > 9) { const k = 3 / Math.sqrt(h); t[i] = k * a * m[i]; t[i + 1] = k * b * m[i]; }
  }
  const f = (v) => v.toFixed(1);
  let d = `${move ? 'M' : 'L'}${f(pts[0][0])},${f(pts[0][1])}`;
  for (let i = 0; i < n - 1; i++) {
    const h = dx[i] / 3;
    d += `C${f(pts[i][0] + h)},${f(pts[i][1] + h * t[i])} ${f(pts[i + 1][0] - h)},${f(pts[i + 1][1] - h * t[i + 1])} ${f(pts[i + 1][0])},${f(pts[i + 1][1])}`;
  }
  return d;
}

function xDates(days, x, y, every) {
  let s = '';
  const last = days.length - 1;
  days.forEach((d, i) => {
    if ((last - i) % every !== 0) return;
    // Edge labels are nudged inward, not dropped: the last day is the one worth naming.
    const anchor = i === last ? 'end' : i === 0 ? 'start' : 'middle';
    s += `<text x="${x(i)}" y="${y}" text-anchor="${anchor}">${fmtDay(d.date)}</text>`;
  });
  return s;
}

const tipRow = (color, label, value) =>
  `<div class="row"><i style="background:${color}"></i>${esc(label)} <span style="margin-left:auto;padding-left:12px">${esc(value)}</span></div>`;

function hitStrips(days, x, T, H, html) {
  const w = days.length > 1 ? x(1) - x(0) : 20;
  return days.map((d, i) => `<rect x="${x(i) - w / 2}" y="${T}" width="${w}" height="${H}" fill="transparent" data-tip="${esc(html(d, i))}"/>`).join('');
}

function countUp(nodes) {
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  nodes.forEach((el) => {
    const final = el.textContent;
    const m = final.match(/^([^\d]*)([\d,.]+)(.*)$/);
    if (!m) return;
    const to = parseFloat(m[2].replace(/,/g, ''));
    const dec = (m[2].split('.')[1] || '').length;
    const t0 = performance.now();
    const step = (t) => {
      const p = Math.min(1, (t - t0) / 900);
      const e = 1 - (1 - p) ** 3;
      const v = (to * e).toFixed(dec);
      el.textContent = p < 1 ? m[1] + (m[2].includes(',') ? Number(v).toLocaleString('en-US', { minimumFractionDigits: dec }) : v) + m[3] : final;
      if (p < 1) requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
  });
}

/* ------------------------------------------------------------------ charts */

/** Each agent's part of the All agents total, dearest first. */
function splitLine() {
  const total = DATA.combined.combined.cost;
  return `<div class="h-split">${EACH.map(([key, x]) => ({ key, x })).sort((a, b) => b.x.combined.cost - a.x.combined.cost)
    .map(({ key, x }) => `<span><i style="background:var(--${key})"></i>${x.cfg.label} <b>${usd(x.combined.cost)}</b> ${Math.round((x.combined.cost / total) * 100)}%</span>`).join('')}</div>`;
}

/** Cost or tokens: one switch for every chart that can count either, as in the app. Cost first, not remembered. */
let byTokens = false;
/** A cell counted in the measure shown, and how that measure is written. */
const measured = (c) => (byTokens ? totalTokens(c) : c.cost);
const written = (v) => (byTokens ? tokens(v) : usd(v));
const tick = (v) => (byTokens ? tokens(v).replace(/\.?0+(?=[KMB]$)/, '') : '$' + v.toFixed(v % 1 ? (v < 1 ? 2 : 1) : 0));
const title = (id, cost, tokenTitle) => { document.getElementById(id).textContent = byTokens ? tokenTitle : cost; };

function drawHead(d) {
  const c = d.combined;
  const first = d.days[0].date, last = d.days[d.days.length - 1].date;
  document.getElementById('v-head').innerHTML = `<div class="headline">
    <div><div class="h-label">${esc(d.cfg.costLabel)}</div>
      <div class="h-big" data-count>${usd(c.cost)}</div>
      <div class="h-sub">across ${d.projects.length} projects · ${d.cfg.models.length} models · ${d.activeDays} active days</div>
      <div class="h-sub faint">${fmtDay(first)} to ${fmtDay(last)}</div>${d.cfg.both ? splitLine() : ''}</div>
    <div><div class="h-label">Total tokens</div>
      <div class="h-num" data-count>${tokens(totalTokens(c))}</div>
      <div class="h-sub">${count(c.msgs)} ${d.cfg.noun}</div></div>
    <div><div class="h-label">Total runtime <button type="button" class="info" aria-label="About runtime" data-tip="${esc('<b>About runtime</b>The sum of gaps between consecutive transcript lines, leaving out any gap over 30 minutes as time away. An approximation, and labelled as one.')}">i</button></div>
      <div class="h-num">${duration(c.runtime)}</div>
      <div class="h-sub">${usd(c.cost / d.activeDays)} avg / active day</div></div>
  </div>`;
  countUp(document.querySelectorAll('#v-head [data-count]'));
}

/** The app's above-trend rule (Onyx's): over 3.5 times the mean of the days shown, 3 by tokens, with three days to compare. */
function spikes(values) {
  if (values.length < 3) return values.map(() => false);
  const mean = values.reduce((s, v) => s + v, 0) / values.length;
  return values.map((v) => v > (byTokens ? 3 : 3.5) * mean);
}

function drawSpend(d) {
  title('spend-title', 'Daily combined spend', 'Daily combined tokens');
  const W = widthOf('v-spend'), H = 340, L = 60, R = 10, T = 10, B = 32;
  const days = d.days.slice(-90);
  const vals = days.map((x) => measured(x.combined));
  const marks = spikes(vals);
  const ticks = niceTicks(Math.max(...vals));
  const top = ticks[4];
  const x = (i) => L + ((W - L - R) * i) / (days.length - 1);
  const y = (v) => H - B - ((H - B - T) * v) / top;
  const line = curve(days.map((dd, i) => [x(i), y(vals[i])]));
  const area = `${line}L${x(days.length - 1)},${y(0)}L${x(0)},${y(0)}Z`;
  const dots = days.map((dd, i) => (marks[i] ? `<circle cx="${x(i)}" cy="${y(vals[i])}" r="4.5" fill="var(--accent)" stroke="var(--surface)" stroke-width="2" class="fade"/>` : '')).join('');
  const largest = [...d.projects].sort((a, b) => (byTokens ? b.tokens - a.tokens : b.cost - a.cost))[0];
  document.getElementById('v-spend').innerHTML =
    `<div class="chart-top"><div class="callout"><span class="callout-label">Largest project</span><span class="callout-name">${esc(largest.name)}</span> <span class="callout-value">${written(byTokens ? largest.tokens : largest.cost)}</span></div></div>
    <svg viewBox="0 0 ${W} ${H}" role="img" aria-label="Daily combined ${byTokens ? 'tokens' : 'spend'} over the last ${days.length} days">
      <defs><linearGradient id="g-spend" x1="0" x2="0" y1="0" y2="1">
        <stop offset="0" stop-color="var(--accent)" stop-opacity="0.45"/><stop offset="1" stop-color="var(--accent)" stop-opacity="0.02"/>
      </linearGradient></defs>
      ${yAxis(ticks, L, W - R, y, tick)}
      <path d="${area}" fill="url(#g-spend)" class="fade"/><path d="${line}" fill="none" stroke="var(--accent)" stroke-width="2" class="fade"/>
      ${dots}${xDates(days, x, H - 6, 10)}
      ${hitStrips(days, x, T, H - B - T, (dd, i) => `<b>${fmtDayLong(dd.date)}</b><span style="color:var(--accent-bright);font-weight:650;font-size:var(--fs-small)">${written(vals[i])}</span>${marks[i] ? ' <small>above trend</small>' : ''}`)}
    </svg>`;
}

function drawCost(d) {
  title('cost-title', 'Cost by model', 'Tokens by model');
  const models = d.cfg.models.map((m, i) => ({ m, c: d.perModel[i] })).sort((a, b) => measured(b.c) - measured(a.c));
  // Room for the longest name at the axis size.
  const W = widthOf('v-cost'), L = Math.min(210, 24 + 8 * Math.max(...models.map(({ m }) => m.id.length))), R = 26, rowH = 42, T = 4;
  const H = T + models.length * rowH + 32;
  const ticks = niceTicks(measured(models[0].c));
  const x = (v) => L + ((W - L - R) * v) / ticks[4];
  let s = '';
  ticks.forEach((v) => {
    s += `<line x1="${x(v)}" x2="${x(v)}" y1="${T}" y2="${H - 28}" stroke="var(--chart-grid)"/><text x="${x(v)}" y="${H - 6}" text-anchor="middle">${tick(v)}</text>`;
  });
  models.forEach(({ m, c }, i) => {
    const by = T + i * rowH + 8, bh = rowH - 16;
    const tip = `<b>${esc(m.id)}</b>${tipRow(modelColor(m), 'Spend', usd(c.cost))}${tipRow(modelColor(m), 'Share', pct(measured(c) / measured(d.combined)))}${tipRow(modelColor(m), 'Tokens', tokens(totalTokens(c)))}`;
    s += `<text x="${L - 10}" y="${by + bh / 2 + 5}" text-anchor="end">${esc(m.id)}</text>`;
    s += `<rect class="draw-x" style="animation-delay:${i * 60}ms" x="${L}" y="${by}" width="${Math.max(2, x(measured(c)) - L)}" height="${bh}" rx="4" fill="${modelColor(m)}" data-tip="${esc(tip)}"/>`;
  });
  document.getElementById('v-cost').innerHTML = `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${byTokens ? 'Tokens' : 'Estimated spend'} per model, largest first">${s}</svg>`;
}

/** The app's own icons, Lucide's (src/UsageApp/Controls/LineIcon.cs). */
const ICONS = {
  sessions: '<path d="M7 11 l2 -2 l-2 -2 M11 13 h4 M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 Z"/>',
  messages: '<path d="M22 17 a2 2 0 0 1 -2 2 H6.828 a2 2 0 0 0 -1.414 0.586 l-2.202 2.202 A0.71 0.71 0 0 1 2 21.286 V5 a2 2 0 0 1 2 -2 h16 a2 2 0 0 1 2 2 Z"/>',
  hourglass: '<path d="M5 22 h14 M5 2 h14 M17 22 v-4.172 a2 2 0 0 0 -0.586 -1.414 L12 12 l-4.414 4.414 A2 2 0 0 0 7 17.828 V22 M7 2 v4.172 a2 2 0 0 0 0.586 1.414 L12 12 l4.414 -4.414 A2 2 0 0 0 17 6.172 V2"/>',
  model: '<path d="M12 20 v2 M12 2 v2 M17 20 v2 M17 2 v2 M2 12 h2 M2 17 h2 M2 7 h2 M20 12 h2 M20 17 h2 M20 7 h2 M7 20 v2 M7 2 v2 M6 4 h12 a2 2 0 0 1 2 2 v12 a2 2 0 0 1 -2 2 h-12 a2 2 0 0 1 -2 -2 v-12 a2 2 0 0 1 2 -2 Z M9 8 h6 a1 1 0 0 1 1 1 v6 a1 1 0 0 1 -1 1 h-6 a1 1 0 0 1 -1 -1 v-6 a1 1 0 0 1 1 -1 Z"/>',
  input: '<path d="M12 17 V3 M6 11 l6 6 l6 -6 M19 21 H5"/>',
  output: '<path d="M18 9 l-6 -6 l-6 6 M12 3 v14 M5 21 h14"/>',
  cache: '<path d="M3 5 a9 3 0 1 0 18 0 a9 3 0 1 0 -18 0 Z M3 5 v14 a9 3 0 0 0 18 0 V5 M3 12 a9 3 0 0 0 18 0"/>',
  peak: '<path d="M8 3 l4 8 l5 -5 l5 15 H2 L8 3 Z"/>',
  calendar: '<path d="M8 2 v3 M16 2 v3 M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 Z M3 9 h18 M8 13 h0.01 M12 13 h0.01 M16 13 h0.01 M8 17 h0.01 M12 17 h0.01 M16 17 h0.01"/>',
  flame: '<path d="M12 3 q1 4 4 6.5 t3 5.5 a1 1 0 0 1 -14 0 a5 5 0 0 1 1 -3 a1 1 0 0 0 5 0 c0 -2 -1.5 -3 -1.5 -5 q0 -2 2.5 -4"/>',
  trophy: '<path d="M10 14.66 V17 a1 1 0 0 1 -1 1 a2 2 0 0 0 -2 2 v2 M14 14.66 V17 a1 1 0 0 0 1 1 a2 2 0 0 1 2 2 v2 M17.916 10 H19.5 A2.5 2.5 0 0 0 22 7.5 V5 a1 1 0 0 0 -1 -1 h-3 M4 22 h16 M6 9 a6 6 0 0 0 12 0 V3 a1 1 0 0 0 -1 -1 H7 a1 1 0 0 0 -1 1 Z M6.084 10 H4.5 A2.5 2.5 0 0 1 2 7.5 V5 a1 1 0 0 1 1 -1 h3"/>',
  clock: '<path d="M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 Z M12 6 v6 l4 2"/>',
};

function drawCards(d) {
  const c = d.combined;
  const top = d.cfg.models.map((m, i) => ({ m, t: totalTokens(d.perModel[i]) })).sort((a, b) => b.t - a.t)[0].m;
  const cached = c.read + c.w5 + c.w1;
  const codex = !d.cfg.writes;
  const cards = [
    ['Sessions', 'sessions', count(d.sessions), `${count(d.sessions - d.subagents)} top-level · ${count(d.subagents)} ${d.cfg.sub}`, 'Each transcript file is a session; subagent files are counted apart.'],
    [d.cfg.Noun, 'messages', count(c.msgs), 'de-duplicated API calls', 'Each API call counted once, however many times it was written to disk.'],
    ['Longest chat', 'hourglass', duration(d.longestChat), `18 Nov · ${d.projects[1].name}`, 'The most active runtime in one chat, measured like total runtime, not first-to-last wall clock.'],
    ['Top model', 'model', `<span class="mdot" style="background:${modelColor(top)}"></span><span class="top-model" style="color:${modelColor(top)}" title="${esc(top.id)}">${esc(top.id)}</span>`, 'by total tokens', null],
    ['Input tokens', 'input', tokens(c.input), 'uncached prompt', 'Prompt tokens charged at the full input rate. Anything served from cache is counted under Cached tokens instead.'],
    ['Output tokens', 'output', tokens(c.output), codex || d.cfg.both ? `incl. ${tokens(c.reasoning)} reasoning` : 'generated', null],
    ['Cached tokens', 'cache', tokens(cached), codex ? 'read from cache' : `${tokens(c.read)} read · ${tokens(c.w5 + c.w1)} written`, null],
    ['Peak tokens', 'peak', tokens(d.peakTokens), `2 Dec · ${d.projects[0].name}`, 'The heaviest single chat, with the subagent threads it spawned folded in.'],
    ['Active days', 'calendar', count(d.activeDays), 'days with any usage', null],
    ['Current streak', 'flame', `${d.current}d`, 'consecutive days', null],
    ['Longest streak', 'trophy', `${d.longest}d`, 'consecutive days', null],
    ['Peak hour', 'clock', hour(d.peakHour), `most ${d.cfg.noun}`, null],
  ];
  document.getElementById('v-cards').innerHTML = cards.map(([label, icon, value, sub, tip]) => `<div class="acard"${tip ? ` data-tip="${esc(tip)}"` : ''}>
      <div class="h-label"><svg viewBox="0 0 24 24" aria-hidden="true">${ICONS[icon]}</svg>${esc(label)}</div>
      <div class="v">${value}</div><div class="s">${esc(sub)}</div></div>`).join('');
}

/** The day's biggest of several series: its name and its value. */
const topOf = (named) => named.reduce((a, b) => (b.v > a.v ? b : a), { name: '', v: 0 });

/** The legend's squares: hover one to light its days, click to keep it. */
const heatSquares = (ramp) => `<span class="hm-squares">${ramp.map((c, i) => `<button type="button" data-step="${i}" aria-pressed="false" style="background:${c}"></button>`).join('')}</span>`;

/**
 * A heat map's key, as the app's (Onyx's HeatmapKey): the lit step's days stand
 * out in every block, and the summary says how many there are and what they span.
 */
function wireHeat(el, max, fmt, root = false) {
  const cells = [...el.querySelectorAll('.hm-cell')], squares = [...el.querySelectorAll('.hm-squares button')];
  const line = el.querySelector('.hm-foot > span'), rest = line.innerHTML;
  const edge = (n) => fmt(max * (root ? (n * n) / 25 : n / 5));
  const say = (n) => {
    const count = cells.filter((c) => c.dataset.step === String(n)).length, days = `${count} ${count === 1 ? 'day' : 'days'}`;
    return n === 0 ? `${days} at ${fmt(0)}` : n === 1 ? `${days} up to ${edge(1)}` : n === 5 ? `${days} over ${edge(4)}` : `${days} between ${edge(n - 1)} and ${edge(n)}`;
  };
  let hovered = null, kept = null;
  const paint = () => {
    const lit = hovered ?? kept;
    el.classList.toggle('hm-lit', lit !== null);
    cells.forEach((c) => c.classList.toggle('on', lit !== null && c.dataset.step === String(lit)));
    squares.forEach((s, i) => { s.classList.toggle('on', i === lit); s.setAttribute('aria-pressed', String(i === kept)); });
    if (lit === null) line.innerHTML = rest;
    else line.textContent = `${say(lit)} · ${kept === lit ? 'click again to clear' : 'click to keep'}`;
  };
  const hover = (n) => { if (hovered !== n) { hovered = n; paint(); } };
  squares.forEach((s, i) => {
    s.setAttribute('aria-label', `Show the ${say(i)}`);
    s.addEventListener('pointerenter', () => hover(i));
    s.addEventListener('focus', () => { if (s.matches(':focus-visible')) hover(i); });
    s.addEventListener('blur', () => hover(null));
    s.addEventListener('click', () => { kept = kept === i ? null : i; paint(); });
  });
  el.querySelector('.hm-squares').addEventListener('pointerleave', () => hover(null));
  paint(); // a map drawn over a lit one starts unlit
}

let heatExpanded = false;
/** Daily activity (spend) or Daily token activity: the same strip, counting a different thing. */
function drawHeat(d) {
  const value = (x) => measured(x.combined);
  const fmt = byTokens ? (v) => `${tokens(v)} tokens` : usd;
  const ramp = d.cfg.ramp[isLight() ? 'light' : 'dark'];
  const byTime = new Map(d.all.map((x) => [x.date.getTime(), value(x)]));
  const max = Math.max(...d.all.map(value));
  const level = (v) => (v <= 0 ? 0 : Math.min(5, Math.max(1, Math.ceil((v / max) * 5))));
  const dayAt = new Map(d.all.map((x) => [x.date.getTime(), x]));
  // The other measure, and the model most of the shown one went to.
  const facts = (t) => {
    const x = dayAt.get(t), top = topOf(d.cfg.models.map((m, i) => ({ name: m.id, v: measured(x.perModel[i]) })));
    const row = (label, v) => `<div class="row">${esc(label)} <span style="margin-left:auto;padding-left:12px">${v}</span></div>`;
    return (byTokens ? row('Cost', usd(x.combined.cost)) : row('Tokens', tokens(totalTokens(x.combined))))
      + (top.v > 0 ? row(top.name, byTokens ? tokens(top.v) : usd(top.v)) : '');
  };
  const mondayOf = (t) => t - ((new Date(t).getUTCDay() + 6) % 7) * DAY_MS;

  function strip(startMon, label) {
    let cells = '<span></span>';
    let lastMonth = -1;
    for (let w = 0; w < 26; w++) {
      const m = new Date(startMon + w * 7 * DAY_MS).getUTCMonth();
      cells += `<span class="hm-month">${m !== lastMonth ? MONTHS[m] : ''}</span>`;
      lastMonth = m;
    }
    ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].forEach((name, dow) => {
      cells += `<span class="hm-day">${name}</span>`;
      for (let w = 0; w < 26; w++) {
        const t = startMon + (w * 7 + dow) * DAY_MS;
        if (t > END.getTime() || !byTime.has(t)) { cells += '<span></span>'; continue; }
        const v = byTime.get(t);
        const tip = `<b>${fmtDayLong(new Date(t))}</b>${v > 0 ? `<span class="tip-value">${fmt(v)}</span>${facts(t)}` : 'No usage'}`;
        cells += `<span class="hm-cell fade${t === END.getTime() ? ' today' : ''}" data-step="${level(v)}" style="background:${ramp[level(v)]}" data-tip="${esc(tip)}"></span>`;
      }
    });
    return (label ? `<div class="hm-block-label">${label}</div>` : '') + `<div class="hm" role="img" aria-label="${byTokens ? 'Tokens' : 'Spend'} per day, ${label || 'the last 26 weeks'}">${cells}</div>`;
  }

  const lastMon = mondayOf(END.getTime());
  let html;
  const sum = (from, to) => d.all.slice(from, to).reduce((s, x) => s + value(x), 0);
  const n = d.all.length;
  const thisWeek = sum(n - 7, n), prevWeek = sum(n - 14, n - 7);
  const change = prevWeek > 0 ? (thisWeek - prevWeek) / prevWeek : 0;
  const expanded = heatExpanded;
  // Green for more and red for less, in both measures, as in the app: more means more work done.
  const trend = change > 0 ? 'up' : change < 0 ? 'down' : '';
  if (!expanded) {
    html = `<div class="hm-top"><b class="${trend}">${change >= 0 ? '↑' : '↓'} ${Math.abs(change * 100).toFixed(0)}%</b> vs previous 7 days</div>`
      + strip(lastMon - 25 * 7 * DAY_MS, '');
  } else {
    html = '';
    const firstMon = mondayOf(d.days[0].date.getTime());
    for (let s0 = firstMon; s0 <= END.getTime(); s0 += 26 * 7 * DAY_MS) {
      const a = new Date(s0), b = new Date(Math.min(s0 + (26 * 7 - 1) * DAY_MS, END.getTime()));
      html += strip(s0, `${MONTHS[a.getUTCMonth()]} ${a.getUTCFullYear()} to ${MONTHS[b.getUTCMonth()]} ${b.getUTCFullYear()}`);
    }
  }
  const shown = expanded ? d.days : d.all.slice(-182);
  const total = shown.reduce((s, x) => s + value(x), 0);
  const active = shown.filter((x) => value(x) > 0).length;
  html += `<div class="hm-foot"><span>${fmt(total)} across ${active} active days ${expanded ? `since ${fmtDay(d.days[0].date)}` : 'in the last 6 months'}</span>
    <button type="button" class="mini-btn" aria-expanded="${expanded}">${expanded ? 'Back to 6 months' : 'Expand'}</button>
    <span class="hm-scale">Less ${heatSquares(ramp)} More</span></div>`;
  title('heat-title', 'Daily activity', 'Daily token activity');
  const el = document.getElementById('v-heat');
  el.innerHTML = html;
  wireHeat(el, max, fmt);
  el.querySelector('.mini-btn').addEventListener('click', () => { heatExpanded = !expanded; drawHeat(d); });
}

/** Stacked areas over days, the first series at the bottom: by project and by agent. Values come in the measure shown. */
function stackedAreas(id, days, series, label) {
  const W = widthOf(id), H = 340, L = 60, R = 10, T = 10, B = 32;
  const totals = days.map((_, i) => series.reduce((s, se) => s + se.vals[i], 0));
  const ticks = niceTicks(Math.max(...totals));
  const x = (i) => L + ((W - L - R) * i) / Math.max(1, days.length - 1);
  const y = (v) => H - B - ((H - B - T) * v) / ticks[4];

  // Back to front: each band fills from its cumulative top down to the
  // baseline, topmost first, so no seams show between bands.
  const tops = [];
  let base = days.map(() => 0);
  series.forEach((se) => { base = base.map((b, i) => b + se.vals[i]); tops.push(base); });
  let layers = '';
  for (let k = series.length - 1; k >= 0; k--) {
    const line = curve(tops[k].map((v, i) => [x(i), y(v)]));
    const fill = `color-mix(in srgb, ${series[k].color} 62%, var(--surface))`;
    layers += `<path d="${line}L${x(days.length - 1)},${y(0)}L${x(0)},${y(0)}Z" style="fill:${fill}" class="fade"/>`
      + `<path d="${line}" fill="none" stroke="${series[k].color}" stroke-width="1.4" class="fade"/>`;
  }
  const every = days.length > 120 ? 30 : days.length > 40 ? 14 : 4;
  document.getElementById(id).innerHTML =
    `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${label}">
      ${yAxis(ticks, L, W - R, y, tick)}${layers}${xDates(days, x, H - 6, every)}
      ${hitStrips(days, x, T, H - B - T, (dd, i) => `<b>${fmtDayLong(dd.date)}</b>` + (series.map((se) => [se, se.vals[i]]).filter(([, v]) => v > 0)
        .sort((a, b) => b[1] - a[1]).map(([se, v]) => tipRow(se.color, se.name, written(v))).join('') || 'No usage'))}
    </svg>`;
}

let agentRange = '30';
/** All agents' own chart, so it is the same whichever agent the gallery shows. */
function drawAgents() {
  title('by-agent-title', 'Daily spend by agent', 'Daily tokens by agent');
  const start = Math.max(...EACH.map(([, d]) => d.all.length)) - (agentRange === 'all' ? DAYS : Number(agentRange));
  const days = DATA.claude.all.slice(Math.max(0, start));
  const series = EACH.map(([key, d]) => ({
    key, name: d.cfg.label, color: d.cfg.accent[isLight() ? 'light' : 'dark'], vals: d.all.slice(Math.max(0, start)).map((x) => measured(x.combined)),
  })).sort((a, b) => b.vals.reduce((s, v) => s + v, 0) - a.vals.reduce((s, v) => s + v, 0));
  stackedAreas('v-agents', days, series, `Daily ${byTokens ? 'tokens' : 'spend'} stacked by agent`);
  // Each agent's own mark, as the switch at the top draws it.
  const mark = (key) => document.querySelector(`#hero-seg [data-agent="${key}"] .seg-mark`).outerHTML;
  document.getElementById('v-agents-legend').innerHTML = series.map((se) =>
    `<span data-agent="${se.key}"><i style="background:${se.color}"></i>${mark(se.key)}${esc(se.name)}</span>`).join('');
}

/** An average, never a total: seven weekdays or six blocks of the day (Onyx's WeekdayChart and TimeOfDayChart). */
function averageColumns(id, columns, label) {
  const W = widthOf(id, 300), H = 320, L = 68, R = 6, T = 10, B = 32;
  const ticks = hourTicks(Math.max(...columns.map((c) => c.average)));
  const y = (v) => H - B - ((H - B - T) * v) / ticks[ticks.length - 1];
  const slot = (W - L - R) / columns.length;
  const bw = Math.min(56, slot * 0.78);
  document.getElementById(id).innerHTML = `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${label}">
    ${yAxis(ticks, L, W - R, y, (v) => (v ? duration(v).replace(/ 0m$/, '') : '0'))}
    ${columns.map((c, i) => {
      const x = L + slot * i;
      const tip = `<b>${esc(c.title)}</b><span style="color:var(--accent-bright);font-weight:650;font-size:var(--fs-small)">${duration(c.average)}</span> average${tipLine('Total', duration(c.total))}<div>From ${c.days} days</div>`;
      return (c.average > 0 ? `<path class="draw" style="animation-delay:${i * 40}ms" fill="var(--accent)" d="${roundedTop(x + (slot - bw) / 2, y(c.average), bw, y(0) - y(c.average))}"/>` : '')
        + `<text x="${x + slot / 2}" y="${H - 6}" text-anchor="middle">${c.label}</text>`
        + `<rect x="${x}" y="${T}" width="${slot}" height="${H - B - T}" fill="transparent" data-tip="${esc(tip)}"/>`;
    }).join('')}
  </svg>`;
}

/** Ticks on whole minutes, so an axis never reads 37m 30s. */
function hourTicks(max) {
  const step = [300, 600, 900, 1200, 1800, 3600, 5400, 7200, 10800, 14400, 21600].find((s) => s * 4 >= max) ?? Math.ceil(max / 4 / 3600) * 3600;
  return [0, 1, 2, 3, 4].map((i) => i * step);
}

const tipLine = (label, value) => `<div class="row" style="margin-top:4px">${label} <span style="margin-left:auto;padding-left:12px">${value}</span></div>`;

/** A column with its top corners rounded, as the app's are. */
function roundedTop(x, y, w, h, r = 5) {
  const q = Math.min(r, h, w / 2);
  return `M${x},${y + h}V${y + q}Q${x},${y} ${x + q},${y}H${x + w - q}Q${x + w},${y} ${x + w},${y + q}V${y + h}Z`;
}

function drawRhythm(d) {
  const days = d.days.slice(-30);
  const sum = (list, of) => list.reduce((s, x) => s + of(x), 0);
  // Monday first, as the heat map above.
  averageColumns('v-weekday', [1, 2, 3, 4, 5, 6, 0].map((w) => {
    const those = days.filter((x) => x.date.getUTCDay() === w);
    const total = sum(those, (x) => x.combined.runtime);
    return { label: WEEKDAYS[w], title: WEEKDAYS_LONG[w], total, average: total / those.length, days: those.length };
  }), 'Average runtime by day of the week');
  averageColumns('v-daytime', [0, 4, 8, 12, 16, 20].map((from) => {
    const total = sum(days, (x) => sum(x.runtimeByHour.slice(from, from + 4), (v) => v));
    return { label: String(from).padStart(2, '0'), title: `${hour(from)} to ${hour((from + 4) % 24)}`, total, average: total / days.length, days: days.length };
  }), 'Average runtime by time of day');
}

let projRange = '30';
function drawProjects(d) {
  title('proj-title', 'Daily spend by project', 'Daily tokens by project');
  const of = (x, name) => (byTokens ? x.projectTokens : x.projects).get(name) ?? 0;
  const days = projRange === 'all' ? d.days : d.days.slice(-Number(projRange));
  // The top eight over the days shown get a band; the rest are summed into Other.
  const inRange = d.projects.map((p) => ({ p, sum: days.reduce((s, x) => s + of(x, p.name), 0) }))
    .filter((x) => x.sum > 0).sort((a, b) => b.sum - a.sum);
  const top = inRange.slice(0, 8);
  const rest = inRange.slice(8);
  const series = top.map(({ p }) => ({ name: p.name, color: p.color, vals: days.map((x) => of(x, p.name)) }));
  if (rest.length) series.push({ name: 'Others', color: 'var(--series-other)', vals: days.map((x) => rest.reduce((s, r) => s + of(x, r.p.name), 0)) });
  stackedAreas('v-proj', days, series, `Daily ${byTokens ? 'tokens' : 'spend'} stacked by project`);
  document.getElementById('v-proj-legend').innerHTML = series.map((se) =>
    `<span><i style="background:${se.color}"></i>${se.name === 'Others' ? '' : logo(se.name)}${esc(se.name)}</span>`).join('');
}

function drawStack(d) {
  const W = widthOf('v-stack'), H = 340, L = 78, R = 10, T = 10, B = 32;
  const days = d.days.slice(-30);
  const spend = !byTokens;
  title('stack-title', 'Daily spend by model', 'Daily tokens by model');
  const val = measured;
  const totals = days.map((x) => val(x.combined));
  const ticks = niceTicks(Math.max(...totals));
  const slot = (W - L - R) / days.length;
  const bw = slot * 0.72;
  const y = (v) => H - B - ((H - B - T) * v) / ticks[4];
  let bars = '';
  days.forEach((dd, i) => {
    if (!dd.combined.msgs) return;
    const bx = L + slot * i + (slot - bw) / 2;
    let acc = 0, rects = '';
    // Dearest model at the base of each column.
    d.cfg.models.forEach((m, mi) => {
      const v = val(dd.perModel[mi]);
      if (v <= 0) return;
      // Only the topmost band is rounded.
      const isTop = acc + v >= val(dd.combined) * 0.9999;
      rects += `<path d="${roundedTop(bx, y(acc + v), bw, y(acc) - y(acc + v), isTop ? 5 : 0)}" fill="${modelColor(m)}"/>`;
      acc += v;
    });
    const tip = `<b>${fmtDayLong(dd.date)}</b>` + d.cfg.models.map((m, mi) => [m, val(dd.perModel[mi])]).filter(([, v]) => v > 0)
      .map(([m, v]) => tipRow(modelColor(m), m.id, spend ? usd(v) : tokens(v))).join('') + `<div style="margin-top:4px">Total ${spend ? usd(acc) : tokens(acc)}</div>`;
    bars += `<g class="draw" style="animation-delay:${i * 15}ms" data-tip="${esc(tip)}">${rects}</g>`;
  });
  const x = (i) => L + slot * i + slot / 2;
  document.getElementById('v-stack').innerHTML =
    `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="Daily ${spend ? 'spend' : 'tokens'} by model, stacked">${yAxis(ticks, L, W - R, y, tick)}${bars}${xDates(days, x, H - 6, 4)}</svg>`;

  const sum = d.cfg.models.map((_, mi) => days.reduce((a, x) => add(a, { ...x.perModel[mi] }), cell()));
  const grand = sum.reduce((s, c) => s + val(c), 0);
  document.getElementById('v-stack-legend').innerHTML = d.cfg.models.map((m, mi) => {
    const c = sum[mi];
    const detail = spend ? '' : `${tokens(c.input)} in · ${tokens(c.output)} out · ${tokens(c.read + c.w5 + c.w1)} cached`;
    return `<div class="mrow"><i style="background:${modelColor(m)}"></i><span>${esc(m.id)}</span><span class="detail">${detail}</span>
      <span class="val">${spend ? usd(c.cost) : tokens(totalTokens(c))}</span><span class="pct">${pct(val(c) / grand)}</span></div>`;
  }).join('');
}

function arc(cx, cy, r0, r1, a0, a1) {
  const p = (r, a) => [cx + r * Math.sin(a), cy - r * Math.cos(a)];
  const large = a1 - a0 > Math.PI ? 1 : 0;
  const [x0, y0] = p(r1, a0), [x1, y1] = p(r1, a1), [x2, y2] = p(r0, a1), [x3, y3] = p(r0, a0);
  return `M${x0},${y0}A${r1},${r1} 0 ${large} 1 ${x1},${y1}L${x2},${y2}A${r0},${r0} 0 ${large} 0 ${x3},${y3}Z`;
}

/** Share of spend or Share of tokens: each ranks the projects by its own measure. */
function drawDonut(d, measure = 'spend') {
  const byTokens = measure === 'tokens';
  const val = (p) => (byTokens ? p.tokens : p.cost);
  const fmt = byTokens ? tokens : usd;
  const total = byTokens ? totalTokens(d.combined) : d.combined.cost;
  const ranked = [...d.projects].sort((a, b) => val(b) - val(a));
  // Only the top nine get a slice; at exactly ten, all ten would.
  const max = ranked.length === 10 ? 10 : 9;
  const slices = ranked.slice(0, max).map((p) => ({ name: p.name, cost: val(p), color: p.color, logo: true }));
  const rest = ranked.slice(max);
  if (rest.length) slices.push({ name: 'Others', cost: rest.reduce((s, p) => s + val(p), 0), color: isLight() ? '#8C909B' : '#5D5D68', n: rest.length });
  let a = 0;
  const gap = 0.012;
  const paths = slices.map((s) => {
    const sweep = (s.cost / total) * Math.PI * 2;
    const path = arc(130, 130, 82, 124, a + gap, a + sweep - gap);
    a += sweep;
    const tip = `<b>${esc(s.name)}</b>${s.n ? `${s.n} projects<br>` : ''}${fmt(s.cost)} · ${pct(s.cost / total)}`;
    return `<path d="${path}" fill="${s.color}" data-n="${esc(s.name)}" data-tip="${esc(tip)}" class="fade"/>`;
  }).join('');
  const legend = slices.map((s) => `<div class="drow" data-n="${esc(s.name)}"><i style="background:${s.color}"></i>
      ${s.logo ? logo(s.name) : '<span></span>'}<span class="n">${esc(s.name)}${s.n ? ` <small style="color:var(--text-faint)">${s.n} projects</small>` : ''}</span>
      <span class="c">${fmt(s.cost)}</span><span class="p">${pct(s.cost / total)}</span></div>`).join('');
  const el = document.getElementById(byTokens ? 'v-donut-tokens' : 'v-donut');
  el.innerHTML = `<div class="donut"><svg viewBox="0 0 260 260" role="img" aria-label="Share of ${measure} by project">${paths}</svg>
      <div class="donut-hole"><b>${fmt(total)}</b><span>across ${d.projects.length} projects</span></div></div>
    <div class="dlegend">${legend}</div>`;
  // Hovering a slice or a row fades every other one, in both rings and both
  // legends. A project folded into Others in one ring lights that ring's Others.
  el.querySelectorAll('[data-n]').forEach((n) => {
    n.addEventListener('pointerenter', () => lightProject(n.dataset.n));
    n.addEventListener('pointerleave', () => lightProject(null));
  });
}

function lightProject(name) {
  for (const id of ['v-donut', 'v-donut-tokens']) {
    const parts = [...document.querySelectorAll(`#${id} [data-n]`)];
    const lit = parts.some((n) => n.dataset.n === name) ? name : 'Others';
    parts.forEach((n) => n.classList.toggle('faded', name !== null && n.dataset.n !== lit));
  }
}

/** The All agents card above the gallery (Agents.astro): the same invented totals, added up and split. */
function drawSplit() {
  const parts = EACH.map(([key, d]) => ({ key, name: d.cfg.label, cost: d.combined.cost })).sort((a, b) => b.cost - a.cost);
  const total = parts.reduce((s, p) => s + p.cost, 0);
  document.getElementById('all-split').innerHTML = `<b class="split-total">${usd(total)}</b>
    <div class="split-bar" role="img" aria-label="${parts.map((p) => `${p.name} ${pct(p.cost / total)}`).join(', ')}">${parts.map((p) => `<span style="flex-grow:${p.cost};background:var(--${p.key})"></span>`).join('')}</div>
    <div class="split-legend">${parts.map((p) => `<span><i style="background:var(--${p.key})"></i>${p.name} <b>${usd(p.cost)}</b> ${Math.round((p.cost / total) * 100)}%</span>`).join('')}</div>`;
}

function drawProjectCards(d) {
  const total = d.combined.cost;
  const html = d.projects.slice(0, 4).map((p, i) => {
    const bar = d.cfg.models.map((m, mi) => {
      const v = p.perModel[mi].cost;
      return v > 0 ? `<span style="width:${(v / p.cost) * 100}%;background:${modelColor(m)};animation-delay:${mi * 80}ms" data-tip="${esc(`<b>${m.id}</b>${usd(v)} · ${pct(v / p.cost)} of this project`)}"></span>` : '';
    }).join('');
    const unmerge = i === 0 ? `<div>↶ Unmerge ${esc(p.name)} (old)</div>` : '';
    return `<div class="pcard" style="--project:${p.color}">
      <div class="pc-top">${logo(p.name, 'logo logo-lg')}
        <div><div class="pc-name">${esc(p.name)}</div><div class="pc-path">C:\\Users\\you\\Projects\\${esc(p.name)}</div></div>
        <div class="pc-cost"><b>${usd(p.cost)}</b><span>${pct(p.cost / total)} of total</span></div></div>
      <div class="pc-bar">${bar}</div>
      <div class="pc-foot"><span>${tokens(p.tokens)} tokens</span><span>${duration(p.runtime)}</span><span>${count(p.msgs / 16 + 1)} sessions</span><span>${p.days} active days</span>
        <span class="open">View breakdown →</span>
        <button type="button" class="dots-btn" aria-expanded="false" aria-label="Options for ${esc(p.name)}">⋯</button></div>
      <div class="menu" hidden>
        <div><i style="background:${p.color}"></i>Change colour…</div>
        <div>✎ Rename…</div>
        <div>⇲ Merge into…</div>${unmerge}
        <div>⊘ Hide from project list</div>
        <hr>
        <div>▣ Set logo…</div>
        <div>▤ Open logos folder</div>
      </div></div>`;
  }).join('');
  const el = document.getElementById('v-pcards');
  el.innerHTML = html;
  el.querySelectorAll('.dots-btn').forEach((b) => b.addEventListener('click', (e) => {
    e.stopPropagation();
    const menu = b.closest('.pcard').querySelector('.menu');
    const open = menu.hidden;
    closeMenus();
    menu.hidden = !open;
    b.setAttribute('aria-expanded', String(open));
  }));
}

function closeMenus() {
  document.querySelectorAll('.pcard .menu').forEach((m) => { m.hidden = true; });
  document.querySelectorAll('.dots-btn').forEach((b) => b.setAttribute('aria-expanded', 'false'));
}

function drawTokens(d) {
  const codex = !d.cfg.writes;
  document.getElementById('v-tokens-note').innerHTML = codex
    ? 'Input is only the uncached part of the prompt, which is why it looks small next to Cached. Reasoning is part of Output, so the row does not sum across.'
    : 'Cache writes are split by lifetime (5 minutes and 1 hour) and priced apart; the column shows their sum.';
  const cols = codex
    ? ['Model', d.cfg.Noun, 'Input', 'Cached', 'Output', 'Reasoning', 'Total tokens', 'Runtime', 'Cost']
    : ['Model', d.cfg.Noun, 'Input', 'Output', ...(d.cfg.both ? ['Reasoning'] : []), 'Cache write', 'Cache read', 'Total tokens', 'Runtime', 'Cost'];
  // Claude Code reports no reasoning, which is not the same as none.
  const thought = (c, m) => (d.cfg.both ? [m?.noReasoning ? '—' : tokens(c.reasoning)] : []);
  const row = (c, m) => codex
    ? [count(c.msgs), tokens(c.input), tokens(c.read), tokens(c.output), tokens(c.reasoning), tokens(totalTokens(c)), duration(c.runtime)]
    : [count(c.msgs), tokens(c.input), tokens(c.output), ...thought(c, m), tokens(c.w5 + c.w1), tokens(c.read), tokens(totalTokens(c)), duration(c.runtime)];
  const body = d.cfg.models.map((m, i) => ({ m, c: d.perModel[i] })).sort((a, b) => b.c.cost - a.c.cost).map(({ m, c }) =>
    `<tr><td><span class="mcell"><i style="background:${modelColor(m)}"></i>${esc(m.id)}</span></td>${row(c, m).map((v) => `<td class="num">${v}</td>`).join('')}<td class="num cost">${usd(c.cost)}</td></tr>`).join('');
  document.getElementById('v-tokens').innerHTML = `<div class="table-wrap"><table>
    <thead><tr>${cols.map((h, i) => `<th class="${i ? 'num' : ''}">${h}</th>`).join('')}</tr></thead>
    <tbody>${body}</tbody>
    <tfoot><tr><td>All models</td>${row(d.combined).map((v) => `<td class="num">${v}</td>`).join('')}<td class="num cost">${usd(d.combined.cost)}</td></tr></tfoot>
  </table></div>`;
}

/* Model prices: an invented unpriced model shows how the app flags one. */
const priceEdits = Object.fromEntries(Object.keys(AGENTS).map((k) => [k, {}]));
/* The table's dragged order, per agent; empty is the default order (ModelSettings.Arrange). */
const priceOrder = Object.fromEntries(Object.keys(AGENTS).map((k) => [k, []]));
let editing = null;
function arrange(rows, order) {
  const rank = new Map(order.map((id, i) => [id, i]));
  return rows.map((r, i) => [r, i])
    .sort((a, b) => (rank.get(a[0].id) ?? Infinity) - (rank.get(b[0].id) ?? Infinity) || a[1] - b[1])
    .map(([r]) => r);
}
function drawPrices(shown) {
  // Prices are set per agent: All agents has no table of its own, in the app too.
  const d = shown.cfg.both ? DATA.claude : shown;
  document.getElementById('prices').dataset.agent = d.key;
  document.getElementById('prices-where').textContent = shown.cfg.both ? 'Each agent’s overview · Claude Code’s here' : 'Overview';
  const codex = !d.cfg.writes;
  const fields = codex ? [['input', 'Input'], ['read', 'Cached input'], ['output', 'Output']]
    : [['input', 'Input'], ['w5', 'Write 5m'], ['w1', 'Write 1h'], ['read', 'Cache read'], ['output', 'Output']];
  const byDefault = d.cfg.models.map((m) => ({ id: m.id, color: modelColor(m), rate: priceEdits[d.key][m.id]?.rate ?? rateOn(m, END), long: m.long }));
  const preview = d.cfg.preview;
  const pe = priceEdits[d.key][preview];
  byDefault.push({ id: preview, color: isLight() ? '#8C909B' : '#9C7A6C', rate: pe?.rate ?? null, unpriced: !pe?.rate });
  const rows = arrange(byDefault, priceOrder[d.key]);
  const name = (r) => priceEdits[d.key][r.id]?.name || r.id;
  const money = (v) => (v === undefined || v === null ? '-' : '$' + (+v).toString());
  const body = rows.map((r, i) => `<tr><td><span class="mcell"><button type="button" class="grip" data-grip="${i}" title="Drag to reorder" aria-label="Move ${esc(name(r))}: drag, or press the up and down arrow keys"></button><i style="background:${priceEdits[d.key][r.id]?.color ?? r.color}"></i>${esc(name(r))}${r.unpriced ? '<span class="flag">unpriced</span>' : ''}</span></td>
      ${fields.map(([k]) => `<td class="num">${r.rate ? money(r.rate[k]) : '-'}</td>`).join('')}
      <td class="num"><button type="button" class="tbl-btn${r.unpriced ? ' primary' : ''}" data-edit="${esc(r.id)}" aria-expanded="${editing === r.id}">${r.unpriced ? 'Set price' : 'Edit'}</button></td></tr>`).join('');
  const el = document.getElementById('v-prices');
  const editRow = rows.find((r) => r.id === editing);
  const swatches = d.cfg.swatches[isLight() ? 'light' : 'dark'];
  const reorder = priceOrder[d.key].length ? '<div class="note"><button type="button" class="tbl-btn" data-act="order">Default order</button></div>' : '';
  // A changed price is said under the table, unless the visitor has set their own.
  const three = (r) => `${money(r.input)}, ${money(r.read)}, ${money(r.output)}`;
  const stamp = (t) => { const x = new Date(t); return `${fmtDay(x)} ${x.getUTCFullYear()}`; };
  const dated = d.cfg.models.filter((m) => m.changes && !priceEdits[d.key][m.id]?.rate).map((m) => {
    const until = stamp(Date.parse(m.changes[0].from) - DAY_MS);
    return `<div class="note">${esc(m.id)}: ${money(m.rate.input)} input, ${money(m.rate.read)} cached, ${money(m.rate.output)} output until ${until}; ${m.changes.map((c) => `${three(c)} from ${stamp(Date.parse(c.from))}`).join('; ')}. Each day is priced at its own rate.</div>`;
  }).join('');
  el.innerHTML = `<div class="table-wrap"><table>
      <thead><tr><th>Model</th>${fields.map(([, h]) => `<th class="num">${h}</th>`).join('')}<th></th></tr></thead>
      <tbody>${body}</tbody></table></div>
    <div class="note">${d.cfg.longNote ? esc(d.cfg.longNote) : 'USD per million tokens.'}</div>${dated}${reorder}
    <div class="editor" ${editRow ? '' : 'hidden'}>
      ${editRow ? `<label class="name-field">Name<input type="text" maxlength="60" data-name value="${esc(name(editRow))}" placeholder="${esc(editRow.id)}"></label>
      <h4>Price for ${esc(editRow.id)}, USD per million tokens</h4>
      <div class="fields">${fields.map(([k, h]) => `<label>${h}<input type="number" min="0" step="0.01" data-f="${k}" value="${editRow.rate?.[k] ?? ''}"></label>`).join('')}</div>
      <div class="swatches" role="group" aria-label="Colour">${swatches.map((c) => `<button type="button" style="background:${c}" data-c="${c}" aria-label="${c}" aria-pressed="${(priceEdits[d.key][editRow.id]?.color ?? editRow.color).toUpperCase() === c}"></button>`).join('')}</div>
      <div class="ed-actions">
        <button type="button" class="tbl-btn" data-act="fill"${codex ? ' hidden' : ''}>Cache rates from input</button>
        <button type="button" class="tbl-btn" data-act="reset">Reset</button>
        <button type="button" class="tbl-btn" data-act="cancel">Cancel</button>
        <button type="button" class="tbl-btn primary" data-act="save">Save</button>
      </div>` : ''}
    </div>`;
  el.querySelectorAll('[data-edit]').forEach((b) => b.addEventListener('click', () => {
    editing = editing === b.dataset.edit ? null : b.dataset.edit;
    drawPrices(d);
  }));
  el.querySelector('[data-act="order"]')?.addEventListener('click', () => { priceOrder[d.key] = []; drawPrices(d); });

  const move = (from, to, refocus) => {
    const ids = rows.map((r) => r.id);
    ids.splice(to, 0, ...ids.splice(from, 1));
    priceOrder[d.key] = ids;
    drawPrices(d);
    if (refocus) el.querySelector(`[data-grip="${to}"]`)?.focus();
  };
  el.querySelectorAll('[data-grip]').forEach((grip) => {
    const from = +grip.dataset.grip;
    grip.addEventListener('keydown', (e) => {
      const to = e.key === 'ArrowUp' ? from - 1 : e.key === 'ArrowDown' ? from + 1 : -1;
      if (to < 0 || to >= rows.length) return;
      e.preventDefault();
      move(from, to, true);
    });
    // As in the app: the row follows the pointer, an accent rule marks where it lands.
    grip.addEventListener('pointerdown', (e) => {
      if (e.button !== 0) return;
      e.preventDefault();
      grip.setPointerCapture(e.pointerId);
      const trs = [...el.querySelectorAll('tbody tr')];
      const boxes = trs.map((t) => t.getBoundingClientRect());
      const row = trs[from];
      row.classList.add('lifted');
      el.classList.add('dragging');
      // Over the lifted row, which would otherwise hide the rule where it lands.
      const wrap = el.querySelector('.table-wrap');
      const wrapTop = wrap.getBoundingClientRect().top;
      const rule = document.createElement('div');
      rule.className = 'drop-rule';
      rule.hidden = true;
      wrap.append(rule);
      let to = from;
      const onMove = (ev) => {
        const dy = Math.max(boxes[0].top - boxes[from].top, Math.min(boxes.at(-1).bottom - boxes[from].bottom, ev.clientY - e.clientY));
        row.style.transform = `translateY(${dy}px)`;
        const middle = boxes[from].top + boxes[from].height / 2 + dy;
        to = boxes.filter((b, i) => i !== from && b.top + b.height / 2 < middle).length;
        rule.hidden = to === from;
        rule.style.top = `${(to < from ? boxes[to].top : boxes[to].bottom) - wrapTop - 1}px`;
      };
      const onEnd = (ev) => {
        grip.removeEventListener('pointermove', onMove);
        grip.removeEventListener('pointerup', onEnd);
        grip.removeEventListener('pointercancel', onEnd);
        el.classList.remove('dragging');
        if (ev.type === 'pointerup' && to !== from) move(from, to, false);
        else drawPrices(d);
      };
      grip.addEventListener('pointermove', onMove);
      grip.addEventListener('pointerup', onEnd);
      grip.addEventListener('pointercancel', onEnd);
    });
  });
  if (!editRow) return;
  let color = priceEdits[d.key][editRow.id]?.color ?? null;
  el.querySelectorAll('[data-c]').forEach((b) => b.addEventListener('click', () => {
    color = b.dataset.c;
    el.querySelectorAll('[data-c]').forEach((x) => x.setAttribute('aria-pressed', String(x === b)));
  }));
  const input = (k) => el.querySelector(`[data-f="${k}"]`);
  el.querySelector('[data-act="fill"]').addEventListener('click', () => {
    const base = parseFloat(input('input').value);
    if (!(base >= 0)) return;
    input('w5').value = +(base * 1.25).toFixed(4);
    input('w1').value = +(base * 2).toFixed(4);
    input('read').value = +(base * 0.1).toFixed(4);
  });
  el.querySelector('[data-act="reset"]').addEventListener('click', () => { delete priceEdits[d.key][editRow.id]; editing = null; drawPrices(d); });
  el.querySelector('[data-act="cancel"]').addEventListener('click', () => { editing = null; drawPrices(d); });
  el.querySelector('[data-act="save"]').addEventListener('click', () => {
    const rate = {};
    for (const [k] of fields) rate[k] = parseFloat(input(k).value) || 0;
    // Blank, or the model string typed back, is no name at all.
    const typed = el.querySelector('[data-name]').value.trim();
    priceEdits[d.key][editRow.id] = { rate, color, name: typed && typed !== editRow.id ? typed : null };
    editing = null;
    drawPrices(d);
  });
}

function drawDaily(d) {
  const codex = !d.cfg.writes;
  const p = d.projects[0];
  const rnd = mulberry32(7);
  const active = d.days.filter((x) => x.projects.has(p.name)).slice(-3).reverse();
  const cols = codex ? ['Date', 'Model', d.cfg.Noun, 'Input', 'Output', 'Cached', 'Runtime', 'Cost']
    : ['Date', 'Model', d.cfg.Noun, 'Input', 'Output', 'Cache write', 'Cache read', 'Runtime', 'Cost'];
  let body = '';
  active.forEach((day) => {
    const share = day.projects.get(p.name) / day.combined.cost;
    const rows = d.cfg.models.map((m, mi) => ({ m, c: day.perModel[mi] })).filter(({ c }) => c.msgs > 0).sort((a, b) => b.c.cost - a.c.cost);
    rows.forEach(({ m, c }, k) => {
      const f = share * (0.85 + rnd() * 0.3);
      const vals = codex ? [count(Math.max(1, c.msgs * f)), tokens(c.input * f), tokens(c.output * f), tokens(c.read * f), duration(c.runtime * f)]
        : [count(Math.max(1, c.msgs * f)), tokens(c.input * f), tokens(c.output * f), tokens((c.w5 + c.w1) * f), tokens(c.read * f), duration(c.runtime * f)];
      body += `<tr><td class="dim">${k === 0 ? day.date.toISOString().slice(0, 10) : ''}</td><td><span class="mcell"><i style="background:${modelColor(m)}"></i>${esc(m.id)}</span></td>
        ${vals.map((v) => `<td class="num">${v}</td>`).join('')}<td class="num cost">${usd(c.cost * f)}</td></tr>`;
    });
  });
  document.getElementById('v-daily').innerHTML = `<div class="table-wrap"><table>
    <thead><tr>${cols.map((h, i) => `<th class="${i > 1 ? 'num' : ''}">${h}</th>`).join('')}</tr></thead><tbody>${body}</tbody></table></div>
    <div class="note">${esc(p.name)}, the three most recent active days.</div>`;
}

function drawTray() {
  // One line per agent; All agents is not one.
  const today = (k) => DATA[k].all[DATA[k].all.length - 1].combined.cost;
  document.getElementById('v-tray').innerHTML = `
    <div class="tray-col"><span class="tray-cap">Hover</span>
      <div class="tooltip-mock">AI Usage${Object.keys(AGENTS).map((k) => `<br>${AGENTS[k].label} today: ${usd(today(k))}`).join('')}</div>
      <div class="taskbar"><span>⌃</span><span class="sel"><img src="favicon.svg" alt="AI Usage tray icon"></span><span>ENG</span><span>21:41</span></div></div>
    <div class="tray-col"><span class="tray-cap">Right-click</span>
      <div class="menu menu-static">
        <div>Open AI Usage</div><div>Refresh now</div><hr>
        <div>✓ Start at login</div><div>✓ Refresh when new data lands</div><hr>
        <div>Exit</div>
      </div></div>`;
}

function drawAll() {
  const d = DATA[agent];
  drawHead(d); drawSpend(d); drawAgents(); drawRhythm(d); drawCost(d); drawCards(d); drawHeat(d); drawProjects(d);
  drawStack(d); drawDonut(d); drawDonut(d, 'tokens'); drawProjectCards(d); drawTokens(d); drawPrices(d); drawDaily(d); drawTray();
}

/* ------------------------------------------------------------------ wiring */

function wireTooltip() {
  const tip = document.getElementById('tip');
  // The "i" whose tip was opened by keyboard, click or tap: it stays until focus leaves.
  let opened = null;
  const hide = () => { tip.hidden = true; opened?.removeAttribute('aria-describedby'); opened = null; };
  const show = (t, x, y) => {
    tip.innerHTML = t.getAttribute('data-tip');
    tip.hidden = false;
    const r = tip.getBoundingClientRect();
    let left = x + 14, top = y + 14;
    if (left + r.width > window.innerWidth - 8) left = x - r.width - 14;
    if (top + r.height > window.innerHeight - 8) top = y - r.height - 14;
    tip.style.left = `${Math.max(8, left)}px`;
    tip.style.top = `${Math.max(8, top)}px`;
  };
  const open = (t) => {
    const r = t.getBoundingClientRect();
    show(t, r.right - 8, r.bottom - 8);
    opened = t;
    t.setAttribute('aria-describedby', 'tip');
  };
  document.addEventListener('pointermove', (e) => {
    const t = e.target.closest && e.target.closest('[data-tip]');
    if (t) show(t, e.clientX, e.clientY);
    else if (!opened) hide();
    else if (opened.isConnected) open(opened);
    else hide();
  });
  const info = (e) => e.target.closest && e.target.closest('.info');
  document.addEventListener('focusin', (e) => { if (info(e)) open(info(e)); });
  document.addEventListener('focusout', (e) => { if (info(e)) hide(); });
  document.addEventListener('click', (e) => { if (info(e)) open(info(e)); });
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape') hide(); });
  // Tabbing to an "i" can scroll the page: its tip follows it rather than closing.
  document.addEventListener('scroll', () => { if (opened?.isConnected) open(opened); else hide(); }, { passive: true });
}

function pickRadio(group, btn) {
  group.querySelectorAll('[role="radio"]').forEach((x) => x.setAttribute('aria-checked', String(x === btn)));
}

/* Module scripts run once the document is parsed, so the gallery exists. */
const pickAgent = (key) => {
  agent = key;
  document.getElementById('charts').dataset.agent = key;
  document.getElementById('measure-seg').dataset.agent = key; // the chosen measure in that agent's colour
  document.getElementById('charts-agent').textContent = DATA[key].cfg.label;
  editing = null;
};
pickAgent(agent);
/** The switches follow down the page, and a redraw can change a chart's height, so the card being read is held where it was. */
function holdReading(redraw) {
  const under = document.querySelector('.header').offsetHeight + document.getElementById('seg-bar').offsetHeight;
  const inGallery = document.getElementById('gallery').getBoundingClientRect().top < under;
  const reading = inGallery && [...document.querySelectorAll('#gallery .viz')].find((v) => v.getBoundingClientRect().bottom > under + 80);
  const before = reading ? reading.getBoundingClientRect().top : 0;
  redraw();
  if (reading) window.scrollBy({ top: reading.getBoundingClientRect().top - before, behavior: 'instant' });
}
document.addEventListener('agentchange', (e) => holdReading(() => { pickAgent(e.detail); drawAll(); }));

const range = document.getElementById('proj-range');
range.querySelectorAll('[role="radio"]').forEach((b) => b.addEventListener('click', () => { projRange = b.dataset.range; pickRadio(range, b); drawProjects(DATA[agent]); }));
const agentDays = document.getElementById('agent-range');
agentDays.querySelectorAll('[role="radio"]').forEach((b) => b.addEventListener('click', () => { agentRange = b.dataset.range; pickRadio(agentDays, b); drawAgents(); }));
// One switch for every chart that can count either, in the bar with the agents (Hero.astro).
const measure = document.getElementById('measure-seg');
measure.querySelectorAll('[role="radio"]').forEach((b) => b.addEventListener('click', () => {
  if ((b.dataset.measure === 'tokens') === byTokens) return;
  byTokens = b.dataset.measure === 'tokens';
  pickRadio(measure, b);
  holdReading(() => {
    const d = DATA[agent];
    drawSpend(d); drawAgents(); drawCost(d); drawHeat(d); drawStack(d); drawProjects(d);
  });
}));

document.addEventListener('click', (e) => { if (!e.target.closest('.menu')) closeMenus(); });
document.addEventListener('keydown', (e) => { if (e.key === 'Escape') closeMenus(); });
// ThemeToggle.astro, and the system theme while no choice is pinned.
document.addEventListener('themechange', drawAll);

wireTooltip();
drawSplit();
drawAll();

// The charts are drawn to the pixel, so a new width needs a new drawing.
let drawnAt = document.getElementById('gallery').clientWidth;
let waiting;
new ResizeObserver(([entry]) => {
  if (Math.abs(entry.contentRect.width - drawnAt) < 1) return;
  clearTimeout(waiting);
  waiting = setTimeout(() => { drawnAt = entry.contentRect.width; drawAll(); }, 150);
}).observe(document.getElementById('gallery'));
