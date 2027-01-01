(() => {
  'use strict';

  const $ = (id) => document.getElementById(id);

  // ---------- Helpers ----------
  const pad = (n) => String(n).padStart(2, '0');
  const dateToStr = (d) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
  const todayStr = () => dateToStr(new Date());
  function strToDate(s) { const [y, m, d] = s.split('-').map(Number); return new Date(y, m - 1, d); }
  function addDays(s, n) { const d = strToDate(s); d.setDate(d.getDate() + n); return dateToStr(d); }
  function mondayOf(s) { const d = strToDate(s); d.setDate(d.getDate() - ((d.getDay() + 6) % 7)); return dateToStr(d); }

  const WEEKDAYS = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'];
  const WEEKDAYS_LONG = ['Montag', 'Dienstag', 'Mittwoch', 'Donnerstag', 'Freitag', 'Samstag', 'Sonntag'];

  function fmtDateShort(s) { const d = strToDate(s); return `${pad(d.getDate())}.${pad(d.getMonth() + 1)}.`; }
  function fmtDuration(mins) {
    if (mins == null) return '–';
    return `${Math.floor(mins / 60)}:${pad(Math.round(mins % 60))} h`;
  }
  function fmtCompact(mins) {
    if (mins == null) return '–';
    return `${Math.floor(mins / 60)}:${pad(Math.round(mins % 60))}`;
  }
  function fmtNum(n, digits = 0) {
    if (n == null || Number.isNaN(n)) return '–';
    return Number(n).toLocaleString('de-DE', { minimumFractionDigits: digits, maximumFractionDigits: digits });
  }
  function fmtK(n) {
    if (n == null) return '–';
    return n >= 1000 ? `${(n / 1000).toLocaleString('de-DE', { maximumFractionDigits: 1 })}k` : String(n);
  }
  function fmtLiters(ml) {
    if (ml == null) return '–';
    return `${(ml / 1000).toLocaleString('de-DE', { maximumFractionDigits: 1 })} l`;
  }

  function appendChildren(node, children) {
    for (const child of children.flat(Infinity)) {
      if (child === null || child === undefined || child === false) continue;
      node.append(child instanceof Node ? child : document.createTextNode(String(child)));
    }
  }
  function el(tag, attrs = {}, ...children) {
    const node = document.createElement(tag);
    for (const [key, value] of Object.entries(attrs)) {
      if (value === null || value === undefined || value === false) continue;
      if (key === 'class') node.className = value;
      else if (key === 'text') node.textContent = value;
      else if (key === 'dataset') Object.assign(node.dataset, value);
      else if (key.startsWith('on') && typeof value === 'function') node.addEventListener(key.slice(2), value);
      else if (value === true) node.setAttribute(key, '');
      else node.setAttribute(key, String(value));
    }
    appendChildren(node, children);
    return node;
  }
  function clear(node, ...children) { node.replaceChildren(); appendChildren(node, children); return node; }

  const SVG_NS = 'http://www.w3.org/2000/svg';
  function svg(tag, attrs = {}, text) {
    const node = document.createElementNS(SVG_NS, tag);
    for (const [key, value] of Object.entries(attrs)) {
      if (value === null || value === undefined) continue;
      node.setAttribute(key, String(value));
    }
    if (text !== undefined) node.textContent = String(text);
    return node;
  }

  let toastTimer = null;
  function toast(message, isError = false) {
    const node = $('toast');
    node.textContent = message;
    node.classList.toggle('error', isError);
    node.hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { node.hidden = true; }, 3200);
  }
  function showError(err) {
    console.error(err);
    toast(err instanceof Error ? err.message : 'Etwas ist schiefgelaufen.', true);
  }

  async function api(path, options = {}) {
    const init = { method: options.method || 'GET', headers: {} };
    if (options.body !== undefined) {
      init.headers['Content-Type'] = 'application/json';
      init.body = JSON.stringify(options.body);
    }
    let res;
    try { res = await fetch(path, init); }
    catch { throw new Error('Server nicht erreichbar. Läuft die lokale App und besteht eine Verbindung?'); }
    if (res.status === 204) return null;
    const text = await res.text();
    let data = null;
    if (text) { try { data = JSON.parse(text); } catch { data = null; } }
    if (!res.ok) {
      if (res.status === 401 && state.session && !path.startsWith('/api/auth/')) {
        state.session = null;
        showAuth('login', 'Deine Sitzung ist abgelaufen. Bitte melde dich erneut an.');
      }
      throw new Error((data && data.error) || `Anfrage fehlgeschlagen (${res.status})`);
    }
    return data;
  }

  const SOURCE_LABELS = { 'apple-watch': 'Apple Watch / Kurzbefehl', manual: 'Manuell', 'apple-health-xml': 'export.xml' };
  const sourceLabel = (source) => SOURCE_LABELS[source] || source;

  // ---------- State ----------
  const state = {
    view: 'auth',
    authMode: 'login',
    session: null,
    tab: 'start',
    day: todayStr(),
    weekStart: mondayOf(todayStr()),
    selected: { mood: null, energy: null, stress: null },
    healthBaseline: {},
    ai: { date: todayStr(), messages: [], busy: false, available: false, pendingBriefing: false },
    onboarding: { step: 1, data: { displayName: '', goal: '', focusAreas: [], accent: 'teal', theme: 'auto' }, error: '', saving: false },
    profileDraft: { focusAreas: [], accent: 'teal', theme: 'auto' },
  };

  const MODULES = [
    { key: 'tasks', icon: '✅', label: 'Aufgaben', desc: 'Tagesaufgaben planen und abhaken' },
    { key: 'habits', icon: '🔁', label: 'Tages-Boxen', desc: 'Gewohnheiten sichtbar machen' },
    { key: 'sleep', icon: '🌙', label: 'Schlaf', desc: 'Schlafdauer und Phasen im Blick' },
    { key: 'health', icon: '💧', label: 'Health', desc: 'Schritte, Wasser und Bewegung' },
    { key: 'checkin', icon: '💚', label: 'Check-in', desc: 'Stimmung, Energie und Stress' },
    { key: 'ai', icon: '✨', label: 'KI-Coach', desc: 'Lokale Briefings und Fragen' },
  ];

  const ACCENTS = {
    teal: { label: 'Teal', light: { accent: '#0f766e', accent2: '#14b8a6', soft: '#ccfbf1', ink: '#115e59', glow: 'rgba(20, 184, 166, 0.22)' }, dark: { accent: '#2dd4bf', accent2: '#5eead4', soft: 'rgba(45, 212, 191, 0.14)', ink: '#99f6e4', glow: 'rgba(45, 212, 191, 0.18)' } },
    violet: { label: 'Violett', light: { accent: '#6d28d9', accent2: '#8b5cf6', soft: '#ede9fe', ink: '#5b21b6', glow: 'rgba(139, 92, 246, 0.22)' }, dark: { accent: '#a78bfa', accent2: '#c4b5fd', soft: 'rgba(167, 139, 250, 0.16)', ink: '#ddd6fe', glow: 'rgba(167, 139, 250, 0.18)' } },
    coral: { label: 'Koralle', light: { accent: '#e11d48', accent2: '#fb7185', soft: '#ffe4e6', ink: '#9f1239', glow: 'rgba(251, 113, 133, 0.22)' }, dark: { accent: '#fb7185', accent2: '#fda4af', soft: 'rgba(251, 113, 133, 0.16)', ink: '#fecdd3', glow: 'rgba(251, 113, 133, 0.18)' } },
    ocean: { label: 'Ozean', light: { accent: '#0369a1', accent2: '#0ea5e9', soft: '#e0f2fe', ink: '#075985', glow: 'rgba(14, 165, 233, 0.22)' }, dark: { accent: '#38bdf8', accent2: '#7dd3fc', soft: 'rgba(56, 189, 248, 0.16)', ink: '#bae6fd', glow: 'rgba(56, 189, 248, 0.18)' } },
    amber: { label: 'Sonne', light: { accent: '#b45309', accent2: '#f59e0b', soft: '#fef3c7', ink: '#92400e', glow: 'rgba(245, 158, 11, 0.24)' }, dark: { accent: '#fbbf24', accent2: '#fcd34d', soft: 'rgba(251, 191, 36, 0.16)', ink: '#fde68a', glow: 'rgba(251, 191, 36, 0.18)' } },
  };

  const THEMES = [
    { key: 'auto', icon: '🌗', label: 'Automatisch', desc: 'Folgt deinem System' },
    { key: 'light', icon: '☀️', label: 'Hell', desc: 'Klar und freundlich' },
    { key: 'dark', icon: '🌙', label: 'Dunkel', desc: 'Abends angenehm' },
  ];

  const GOAL_IDEAS = ['Besser schlafen', 'Mehr bewegen', 'Weniger Stress', 'Aufgaben im Griff', 'Mehr Wasser trinken', 'Achtsamer werden'];
  const BRIEFING_PROMPT = 'Erstelle ein kurzes Tages-Briefing für den gewählten Tag: Was steht an, was ist erledigt, und was sind 1 bis 3 konkrete nächste Schritte?';
  const WEEK_PROMPT = 'Erstelle einen Wochen-Rückblick für die angezeigte Woche: Nenne Muster bei Schlaf, Aufgaben, Boxen und Stimmung und gib 1 bis 3 realistische Vorschläge für die nächste Woche.';

  // ---------- Design / Personalisierung ----------
  function resolveTheme(mode) {
    if (mode === 'light' || mode === 'dark') return mode;
    return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  }

  function applyAppearance(profile) {
    const accentKey = profile && ACCENTS[profile.accent] ? profile.accent : 'teal';
    const mode = profile && ['auto', 'light', 'dark'].includes(profile.theme) ? profile.theme : 'auto';
    const theme = resolveTheme(mode);
    const palette = ACCENTS[accentKey][theme];
    const root = document.documentElement;
    root.dataset.theme = theme;
    root.dataset.accent = accentKey;
    root.style.setProperty('--accent', palette.accent);
    root.style.setProperty('--accent-2', palette.accent2);
    root.style.setProperty('--accent-soft', palette.soft);
    root.style.setProperty('--accent-ink', palette.ink);
    root.style.setProperty('--accent-glow', palette.glow);
    const meta = $('theme-color-meta');
    if (meta) meta.setAttribute('content', theme === 'dark' ? '#0b1220' : palette.accent);
  }

  function applyDefaultAppearance() { applyAppearance({ accent: 'teal', theme: 'auto' }); }

  function initThemeWatcher() {
    if (!window.matchMedia) return;
    const media = window.matchMedia('(prefers-color-scheme: dark)');
    const handler = () => {
      if (state.view === 'onboarding') applyAppearance(state.onboarding.data);
      else if (state.view === 'app' && state.session) applyAppearance(state.session.profile);
      else applyDefaultAppearance();
    };
    if (media.addEventListener) media.addEventListener('change', handler);
    else if (media.addListener) media.addListener(handler);
  }

  function hasFocus(key) {
    const areas = state.session && state.session.profile ? state.session.profile.focusAreas : null;
    return Array.isArray(areas) && areas.includes(key);
  }

  function applyFocusAreas() {
    for (const module of MODULES) {
      document.querySelectorAll(`[data-module="${module.key}"]`).forEach((node) => { node.hidden = !hasFocus(module.key); });
    }
    const mentalTab = $('tab-mental');
    if (mentalTab) mentalTab.hidden = !hasFocus('checkin');
    const aiTab = $('tab-ai');
    if (aiTab) aiTab.hidden = !hasFocus('ai');
    $('day-focus-empty').hidden = ['tasks', 'habits', 'sleep', 'health', 'checkin'].some(hasFocus);
  }

  function fmtLongDate(date) {
    try { return new Intl.DateTimeFormat('de-DE', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(date); }
    catch { return dateToStr(date); }
  }

  function greetingFor(date = new Date()) {
    const hour = date.getHours();
    if (hour < 5) return 'Gute Nacht';
    if (hour < 11) return 'Guten Morgen';
    if (hour < 18) return 'Hallo';
    return 'Guten Abend';
  }

  // ---------- Anmeldung / Konto ----------
  function setBodyMode(mode) {
    state.view = mode;
    document.body.classList.toggle('auth-mode', mode !== 'app');
    $('auth-screen').hidden = mode !== 'auth';
    $('onboarding-screen').hidden = mode !== 'onboarding';
    $('app-header').hidden = mode !== 'app';
    $('main').hidden = mode !== 'app';
    $('tabbar').hidden = mode !== 'app';
    window.scrollTo(0, 0);
  }

  function showAuth(mode = 'login', message = '') {
    state.authMode = mode === 'register' ? 'register' : 'login';
    setBodyMode('auth');
    applyDefaultAppearance();
    const registering = state.authMode === 'register';
    $('auth-title').textContent = registering ? 'Konto erstellen' : 'Willkommen zurück';
    $('auth-subtitle').textContent = registering ? 'Starte deinen persönlichen Planner. Alles bleibt lokal auf diesem PC.' : 'Melde dich mit deinem lokalen Konto an.';
    $('auth-submit').textContent = registering ? 'Konto erstellen' : 'Anmelden';
    $('auth-toggle').textContent = registering ? 'Lieber anmelden' : 'Jetzt registrieren';
    $('auth-repeat-row').hidden = !registering;
    $('auth-password').setAttribute('autocomplete', registering ? 'new-password' : 'current-password');
    const errorNode = $('auth-error');
    errorNode.hidden = !message;
    errorNode.textContent = message || '';
    $('auth-form').reset();
  }

  function showAuthError(message) {
    const node = $('auth-error');
    node.textContent = message;
    node.hidden = false;
  }

  function toggleAuthMode() {
    showAuth(state.authMode === 'login' ? 'register' : 'login');
  }

  async function submitAuth(event) {
    event.preventDefault();
    const registering = state.authMode === 'register';
    const username = $('auth-username').value.trim();
    const password = $('auth-password').value;
    $('auth-error').hidden = true;
    if (!username || !password) { showAuthError('Bitte Benutzername und Passwort eingeben.'); return; }
    if (registering) {
      if (password.length < 8) { showAuthError('Das Passwort muss mindestens 8 Zeichen lang sein.'); return; }
      if (password !== $('auth-repeat').value) { showAuthError('Die Passwörter stimmen nicht überein.'); return; }
    }
    const button = $('auth-submit');
    button.disabled = true;
    try {
      const data = await api(registering ? '/api/auth/register' : '/api/auth/login', { method: 'POST', body: { username, password } });
      $('auth-form').reset();
      onSession(data);
    } catch (err) {
      showAuthError(err instanceof Error ? err.message : 'Das hat nicht geklappt.');
    } finally {
      button.disabled = false;
    }
  }

  function onSession(data) {
    state.session = data;
    state.ai.messages = [];
    state.ai.date = todayStr();
    state.ai.pendingBriefing = false;
    applyAppearance(data.profile);
    if (!data.profile || !data.profile.onboardingDone) startOnboarding();
    else enterApp();
  }

  function updateHeader() {
    const profile = state.session.profile;
    const name = profile.displayName || state.session.user.username;
    $('header-name').textContent = name;
    $('avatar-initial').textContent = (name.trim()[0] || '?').toUpperCase();
  }

  function enterApp() {
    setBodyMode('app');
    applyAppearance(state.session.profile);
    applyFocusAreas();
    updateHeader();
    $('ai-date').value = state.ai.date;
    state.ai.available = false;
    state.ai.busy = false;
    setAiBusy(false);
    showTab('start');
  }

  async function logout() {
    try { await api('/api/auth/logout', { method: 'POST' }); } catch { /* lokal trotzdem abmelden */ }
    state.session = null;
    state.ai.messages = [];
    state.ai.available = false;
    state.ai.pendingBriefing = false;
    state.tab = 'start';
    showAuth('login');
  }

  async function bootSession() {
    try {
      const data = await api('/api/auth/me');
      onSession(data);
    } catch (err) {
      showAuth('login');
      if (err instanceof Error && /Server nicht erreichbar/.test(err.message)) showAuthError(err.message);
    }
  }

  // ---------- Kennenlernen (Onboarding) ----------
  const OB_LABELS = ['Hallo', 'Dein Ziel', 'Bereiche', 'Dein Look'];

  function startOnboarding() {
    const profile = (state.session && state.session.profile) || {};
    const allKeys = MODULES.map((module) => module.key);
    state.onboarding = {
      step: 1,
      data: {
        displayName: profile.displayName || state.session.user.username,
        goal: profile.goal || '',
        focusAreas: Array.isArray(profile.focusAreas) && profile.focusAreas.length ? allKeys.filter((key) => profile.focusAreas.includes(key)) : allKeys.slice(),
        accent: ACCENTS[profile.accent] ? profile.accent : 'teal',
        theme: ['auto', 'light', 'dark'].includes(profile.theme) ? profile.theme : 'auto',
      },
      error: '',
      saving: false,
    };
    setBodyMode('onboarding');
    applyAppearance(state.onboarding.data);
    renderOnboarding();
  }

  function moduleCards(selected, onToggle) {
    return el('div', { class: 'module-grid' }, MODULES.map((module) => {
      const on = selected.includes(module.key);
      return el('button', {
        type: 'button', class: `module-card ${on ? 'on' : ''}`, 'aria-pressed': String(on),
        onclick: () => onToggle(module.key),
      },
      el('span', { class: 'module-ico', 'aria-hidden': 'true', text: module.icon }),
      el('span', { class: 'module-text' }, el('strong', { text: module.label }), el('span', { class: 'muted small', text: module.desc })),
      el('span', { class: 'module-check', 'aria-hidden': 'true', text: on ? '✓' : '' }));
    }));
  }

  function toggleFocus(list, key) {
    if (list.includes(key)) return list.filter((item) => item !== key);
    return MODULES.map((module) => module.key).filter((item) => item === key || list.includes(item));
  }

  function swatchButtons(selected, onPick) {
    return el('div', { class: 'swatches' }, Object.entries(ACCENTS).map(([key, def]) => el('button', {
      type: 'button', class: `swatch ${selected === key ? 'on' : ''}`, 'aria-label': `Akzentfarbe ${def.label}`, 'aria-pressed': String(selected === key), title: def.label,
      style: `--sw1:${def.light.accent};--sw2:${def.light.accent2}`,
      onclick: () => onPick(key),
    }, selected === key ? '✓' : '')));
  }

  function themeButtons(selected, onPick) {
    return el('div', { class: 'theme-options' }, THEMES.map((theme) => el('button', {
      type: 'button', class: `theme-card ${selected === theme.key ? 'on' : ''}`, 'aria-pressed': String(selected === theme.key),
      onclick: () => onPick(theme.key),
    }, el('span', { class: 'theme-ico', 'aria-hidden': 'true', text: theme.icon }), el('strong', { text: theme.label }), el('span', { class: 'muted small', text: theme.desc }))));
  }

  function renderOnboarding() {
    const ob = state.onboarding;
    const data = ob.data;
    const progress = clear($('ob-progress'));
    for (let i = 1; i <= OB_LABELS.length; i++) {
      progress.append(el('span', { class: `ob-dot ${i === ob.step ? 'active' : ''} ${i < ob.step ? 'done' : ''}` },
        el('span', { class: 'ob-dot-num', text: String(i) }), el('span', { class: 'ob-dot-label', text: OB_LABELS[i - 1] })));
    }
    const wrap = clear($('ob-step'));
    const art = (emoji) => el('div', { class: 'ob-art', 'aria-hidden': 'true' }, el('span', { text: emoji }));
    const actions = el('div', { class: 'ob-actions' });
    if (ob.step > 1) {
      actions.append(el('button', { type: 'button', class: 'btn ghost', onclick: () => { ob.error = ''; ob.step -= 1; renderOnboarding(); } }, 'Zurück'));
    }
    const nextLabel = ob.saving ? 'Speichern …' : (ob.step === OB_LABELS.length ? 'Planer starten' : 'Weiter');
    actions.append(el('button', { type: 'button', class: 'btn primary', disabled: ob.saving, onclick: onboardingNext }, nextLabel));

    if (ob.step === 1) {
      wrap.append(art('👋'),
        el('h2', { text: `Schön, dass du da bist, ${state.session.user.username}!` }),
        el('p', { class: 'muted', text: 'Lass uns deinen Planner in vier kurzen Schritten auf dich zuschneiden. Wie sollen wir dich nennen?' }),
        el('label', { class: 'field' }, 'Dein Name',
          el('input', { type: 'text', id: 'ob-name', maxlength: 40, autocomplete: 'given-name', placeholder: 'z. B. Jonas', value: data.displayName, oninput: (event) => { data.displayName = event.target.value; } })),
        el('p', { class: 'muted small', text: 'Diesen Namen zeigt der Planner in der Begrüßung.' }),
        el('p', { class: 'form-error', role: 'alert', hidden: !ob.error, text: ob.error || '' }),
        actions);
    } else if (ob.step === 2) {
      const chips = el('div', { class: 'chip-picker' }, GOAL_IDEAS.map((idea) => el('button', {
        type: 'button', class: `pick-chip ${data.goal === idea ? 'on' : ''}`, 'aria-pressed': String(data.goal === idea),
        onclick: () => { data.goal = idea; ob.error = ''; renderOnboarding(); },
      }, idea)));
      wrap.append(art('🎯'),
        el('h2', { text: 'Was möchtest du gerade erreichen?' }),
        el('p', { class: 'muted', text: 'Ein Ziel reicht. Es erscheint als Motivation auf deinem Start-Dashboard – du kannst es jederzeit ändern.' }),
        el('label', { class: 'field' }, 'Dein Ziel (optional)',
          el('input', { type: 'text', id: 'ob-goal', maxlength: 200, placeholder: 'z. B. Mehr Energie im Alltag', value: data.goal, oninput: (event) => { data.goal = event.target.value; } })),
        el('div', { class: 'chip-picker-label muted small', text: 'Oder wähle eine Idee:' }), chips,
        el('p', { class: 'form-error', role: 'alert', hidden: !ob.error, text: ob.error || '' }),
        actions);
    } else if (ob.step === 3) {
      wrap.append(art('🧩'),
        el('h2', { text: 'Was soll dein Planner abdecken?' }),
        el('p', { class: 'muted', text: 'Wähle die Bereiche, die du sehen möchtest. Ausgeblendete Bereiche verschwinden aus Tag, Woche und Start.' }),
        moduleCards(data.focusAreas, (key) => { data.focusAreas = toggleFocus(data.focusAreas, key); ob.error = ''; renderOnboarding(); }),
        el('p', { class: 'form-error', role: 'alert', hidden: !ob.error, text: ob.error || '' }),
        actions);
    } else {
      const preview = el('div', { class: 'look-preview', 'aria-hidden': 'true' },
        el('div', { class: 'lp-top' }, el('span', { class: 'lp-dot' }), el('span', { class: 'lp-line' }), el('span', { class: 'lp-pill', text: 'Heute' })),
        el('div', { class: 'lp-body' },
          el('div', { class: 'lp-ring' }, el('span', { text: '75%' })),
          el('div', { class: 'lp-bars' }, el('span', { style: 'height:35%' }), el('span', { style: 'height:62%' }), el('span', { style: 'height:48%' }), el('span', { style: 'height:88%' }), el('span', { style: 'height:70%' }), el('span', { style: 'height:95%' }))));
      wrap.append(art('🎨'),
        el('h2', { text: 'Dein Look, deine Stimmung' }),
        el('p', { class: 'muted', text: 'Wähle eine Akzentfarbe und ein Design. Die Vorschau zeigt dir sofort das Ergebnis.' }),
        el('div', { class: 'fieldset-plain' }, el('span', { class: 'field-legend', text: 'Akzentfarbe' }), swatchButtons(data.accent, (key) => { data.accent = key; applyAppearance(data); renderOnboarding(); })),
        el('div', { class: 'fieldset-plain' }, el('span', { class: 'field-legend', text: 'Design' }), themeButtons(data.theme, (key) => { data.theme = key; applyAppearance(data); renderOnboarding(); })),
        preview,
        el('p', { class: 'form-error', role: 'alert', hidden: !ob.error, text: ob.error || '' }),
        actions);
    }
  }

  async function onboardingNext() {
    const ob = state.onboarding;
    const data = ob.data;
    if (ob.saving) return;
    ob.error = '';
    if (ob.step === 1) {
      data.displayName = data.displayName.trim();
      if (!data.displayName) { ob.error = 'Bitte gib einen Namen ein.'; renderOnboarding(); return; }
      if (data.displayName.length > 40) { ob.error = 'Der Name darf höchstens 40 Zeichen lang sein.'; renderOnboarding(); return; }
    } else if (ob.step === 2) {
      data.goal = data.goal.trim();
      if (data.goal.length > 200) { ob.error = 'Das Ziel darf höchstens 200 Zeichen lang sein.'; renderOnboarding(); return; }
    } else if (ob.step === 3) {
      if (data.focusAreas.length === 0) { ob.error = 'Bitte wähle mindestens einen Bereich.'; renderOnboarding(); return; }
    }
    if (ob.step < OB_LABELS.length) {
      ob.step += 1;
      renderOnboarding();
      window.scrollTo(0, 0);
      return;
    }
    ob.saving = true;
    renderOnboarding();
    try {
      const res = await api('/api/auth/profile', {
        method: 'PUT',
        body: { displayName: data.displayName, goal: data.goal, focusAreas: data.focusAreas, accent: data.accent, theme: data.theme, completeOnboarding: true },
      });
      state.session = res;
      ob.saving = false;
      enterApp();
      toast(`Willkommen, ${res.profile.displayName}!`);
    } catch (err) {
      ob.saving = false;
      ob.error = err instanceof Error ? err.message : 'Speichern hat nicht geklappt.';
      renderOnboarding();
    }
  }

  // ---------- Profil & Einstellungen ----------
  function renderProfile() {
    const profile = state.session.profile;
    const name = profile.displayName || state.session.user.username;
    $('profile-username').textContent = state.session.user.username;
    $('profile-name').value = name;
    $('profile-goal').value = profile.goal || '';
    $('profile-initial').textContent = (name.trim()[0] || '?').toUpperCase();
    state.profileDraft = {
      focusAreas: MODULES.map((module) => module.key).filter((key) => (profile.focusAreas || []).includes(key)),
      accent: ACCENTS[profile.accent] ? profile.accent : 'teal',
      theme: ['auto', 'light', 'dark'].includes(profile.theme) ? profile.theme : 'auto',
    };
    $('profile-error').hidden = true;
    renderProfileChoices();
  }

  function renderProfileChoices() {
    const draft = state.profileDraft;
    clear($('profile-modules')).append(moduleCards(draft.focusAreas, (key) => {
      draft.focusAreas = toggleFocus(draft.focusAreas, key);
      renderProfileChoices();
    }));
    clear($('profile-accents')).append(swatchButtons(draft.accent, (key) => {
      draft.accent = key;
      renderProfileChoices();
    }));
    clear($('profile-themes')).append(themeButtons(draft.theme, (key) => {
      draft.theme = key;
      renderProfileChoices();
    }));
  }

  async function saveProfile(event) {
    event.preventDefault();
    const errorNode = $('profile-error');
    errorNode.hidden = true;
    const displayName = $('profile-name').value.trim();
    const goal = $('profile-goal').value.trim();
    if (!displayName) { errorNode.textContent = 'Bitte gib einen Anzeigenamen ein.'; errorNode.hidden = false; return; }
    if (state.profileDraft.focusAreas.length === 0) { errorNode.textContent = 'Bitte wähle mindestens einen Bereich.'; errorNode.hidden = false; return; }
    const button = $('profile-save');
    button.disabled = true;
    try {
      const res = await api('/api/auth/profile', {
        method: 'PUT',
        body: { displayName, goal, focusAreas: state.profileDraft.focusAreas, accent: state.profileDraft.accent, theme: state.profileDraft.theme, completeOnboarding: true },
      });
      state.session = res;
      applyAppearance(res.profile);
      applyFocusAreas();
      updateHeader();
      toast('Profil gespeichert.');
      showTab('start');
    } catch (err) {
      errorNode.textContent = err instanceof Error ? err.message : 'Speichern hat nicht geklappt.';
      errorNode.hidden = false;
    } finally {
      button.disabled = false;
    }
  }

  // ---------- Dashboard-Grafiken ----------
  function ringSvg(percent, size = 96, stroke = 10) {
    const p = Math.max(0, Math.min(1, Number.isFinite(percent) ? percent : 0));
    const r = (size - stroke) / 2;
    const c = 2 * Math.PI * r;
    const root = svg('svg', { viewBox: `0 0 ${size} ${size}`, class: `ring ${size < 70 ? 'ring-small' : ''}`, role: 'img', 'aria-label': `${Math.round(p * 100)} Prozent` });
    root.append(svg('circle', { cx: size / 2, cy: size / 2, r, class: 'ring-track', 'stroke-width': stroke, fill: 'none' }));
    root.append(svg('circle', { cx: size / 2, cy: size / 2, r, class: 'ring-fill', 'stroke-width': stroke, fill: 'none', 'stroke-dasharray': c.toFixed(1), 'stroke-dashoffset': (c * (1 - p)).toFixed(1), transform: `rotate(-90 ${size / 2} ${size / 2})` }));
    root.append(svg('text', { x: size / 2, y: size / 2 + 1, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'ring-value' }, `${Math.round(p * 100)}%`));
    return root;
  }

  function ringStat(percent, label, caption) {
    return el('div', { class: 'ring-stat' }, ringSvg(percent), el('div', { class: 'ring-caption' }, el('strong', { text: label }), el('span', { class: 'muted small', text: caption })));
  }

  function lineChart(entries) {
    if (!entries || entries.length === 0) {
      return el('p', { class: 'muted small', text: 'Noch keine Check-ins. Trage heute deine Stimmung ein – dann erscheint hier dein Verlauf.' });
    }
    const width = 320, height = 150, left = 24, right = 10, top = 14, bottom = 24;
    const innerW = width - left - right, innerH = height - top - bottom;
    const n = entries.length;
    const x = (i) => (n === 1 ? left + innerW / 2 : left + (innerW * i) / (n - 1));
    const y = (v) => top + innerH * (1 - (Math.max(1, Math.min(5, v)) - 1) / 4);
    const root = svg('svg', { viewBox: `0 0 ${width} ${height}`, class: 'line-chart', role: 'img', 'aria-label': 'Stimmung und Energie im Verlauf' });
    for (const level of [1, 3, 5]) {
      root.append(svg('line', { x1: left, y1: y(level), x2: width - right, y2: y(level), class: 'line-grid' }));
      root.append(svg('text', { x: left - 6, y: y(level) + 3, 'text-anchor': 'end', class: 'line-axis-label' }, String(level)));
    }
    const series = [{ key: 'mood', cls: 'line-mood', name: 'Stimmung' }, { key: 'energy', cls: 'line-energy', name: 'Energie' }];
    for (const item of series) {
      const points = entries.map((entry, i) => ({ x: x(i), y: y(entry[item.key]), v: entry[item.key], date: entry.date }));
      if (points.length > 1) root.append(svg('polyline', { points: points.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' '), class: `line-path ${item.cls}`, fill: 'none' }));
      points.forEach((point) => {
        const dot = svg('circle', { cx: point.x, cy: point.y, r: 3, class: `line-dot ${item.cls}` });
        dot.append(svg('title', {}, `${fmtDateShort(point.date)} · ${item.name} ${point.v}/5`));
        root.append(dot);
      });
    }
    root.append(svg('text', { x: left, y: height - 6, class: 'line-axis-label', 'text-anchor': 'start' }, fmtDateShort(entries[0].date)));
    if (n > 1) root.append(svg('text', { x: width - right, y: height - 6, class: 'line-axis-label', 'text-anchor': 'end' }, fmtDateShort(entries[entries.length - 1].date)));
    return el('div', {}, el('div', { class: 'chart-legend' }, el('span', { class: 'legend-mood' }, '● Stimmung'), el('span', { class: 'legend-energy' }, '● Energie')), root);
  }

  async function loadStart() {
    const today = todayStr();
    try {
      const [day, week, mental, aiStatus] = await Promise.all([
        api(`/api/day/${today}`),
        api(`/api/week/${mondayOf(today)}`),
        hasFocus('checkin') ? api('/api/mental?days=14') : Promise.resolve(null),
        hasFocus('ai') ? api('/api/ai/status').catch(() => null) : Promise.resolve(null),
      ]);
      renderStart(day, week, mental, aiStatus);
    } catch (err) { showError(err); }
  }

  function renderStart(day, week, mental, aiStatus) {
    const today = todayStr();
    const profile = state.session.profile;
    const name = profile.displayName || state.session.user.username;
    const summary = week.days.find((entry) => entry.date === today) || { tasksDone: 0, tasksTotal: 0, habitsDone: 0, habitsTotal: 0, sleepMinutes: null, steps: null, waterMl: null, activeMinutes: null, restingHr: null, weightKg: null, mood: null, energy: null, stress: null };

    const hero = clear($('start-hero'));
    hero.append(el('span', { class: 'hero-ring', 'aria-hidden': 'true' }));
    const content = el('div', { class: 'hero-content' });
    content.append(el('p', { class: 'hero-date', text: fmtLongDate(new Date()) }));
    content.append(el('h2', { class: 'hero-title', text: `${greetingFor()}, ${name}!` }));
    content.append(el('p', { class: 'hero-goal', text: profile.goal ? `🎯 ${profile.goal}` : 'Dein Tag. Dein Tempo. Dein Plan.' }));
    const focusModules = MODULES.filter((module) => hasFocus(module.key));
    if (focusModules.length > 0) {
      content.append(el('div', { class: 'hero-chips' }, focusModules.map((module) => el('span', { class: 'hero-chip', text: `${module.icon} ${module.label}` }))));
    }
    const heroStats = [];
    if (hasFocus('tasks')) heroStats.push(`✅ ${summary.tasksDone}/${summary.tasksTotal} Aufgaben`);
    if (hasFocus('habits')) heroStats.push(`🔁 ${summary.habitsDone}/${summary.habitsTotal} Boxen`);
    if (hasFocus('sleep') && summary.sleepMinutes != null) heroStats.push(`🌙 ${fmtDuration(summary.sleepMinutes)} Schlaf`);
    if (hasFocus('health')) {
      if (summary.steps != null) heroStats.push(`👟 ${fmtNum(summary.steps, 0)} Schritte`);
      if (summary.waterMl != null) heroStats.push(`💧 ${fmtLiters(summary.waterMl)} Wasser`);
    }
    if (hasFocus('checkin') && summary.mood != null) heroStats.push(`💚 Stimmung ${summary.mood}/5`);
    if (heroStats.length > 0) content.append(el('div', { class: 'hero-stats' }, heroStats.map((text) => el('span', { class: 'hero-stat', text }))));
    const emptyData = day.tasks.length === 0 && day.habits.length === 0 && week.habits.length === 0 &&
      !week.days.some((entry) => entry.sleepMinutes != null || entry.steps != null || entry.waterMl != null) &&
      !(mental && mental.entries && mental.entries.length);
    if (emptyData) content.append(el('p', { class: 'hero-hint', text: 'Tipp: Lege im Tab „Tag“ deine erste Aufgabe an oder mache einen Check-in.' }));
    hero.append(content);

    const showToday = hasFocus('tasks') || hasFocus('habits');
    $('start-card-today').hidden = !showToday;
    $('start-card-tasks').hidden = !hasFocus('tasks');
    $('start-card-sleep').hidden = !hasFocus('sleep');
    $('start-card-health').hidden = !hasFocus('health');
    $('start-card-mood').hidden = !hasFocus('checkin');
    $('start-card-habits').hidden = !hasFocus('habits');
    $('start-card-ai').hidden = !hasFocus('ai');

    if (showToday) {
      const wrap = clear($('start-today'));
      const rings = el('div', { class: 'ring-row' });
      if (hasFocus('tasks')) rings.append(ringStat(summary.tasksTotal > 0 ? summary.tasksDone / summary.tasksTotal : 0, 'Aufgaben', `${summary.tasksDone} von ${summary.tasksTotal} erledigt`));
      if (hasFocus('habits')) rings.append(ringStat(summary.habitsTotal > 0 ? summary.habitsDone / summary.habitsTotal : 0, 'Tages-Boxen', `${summary.habitsDone} von ${summary.habitsTotal} erledigt`));
      wrap.append(rings);
      if (hasFocus('tasks')) {
        const openTasks = day.tasks.filter((task) => !task.done);
        if (day.tasks.length === 0) wrap.append(el('p', { class: 'muted small', text: 'Heute sind noch keine Aufgaben eingetragen.' }));
        else if (openTasks.length === 0) wrap.append(el('p', { class: 'done-note', text: '🎉 Alle Aufgaben für heute erledigt.' }));
        else wrap.append(el('ul', { class: 'mini-list' }, openTasks.slice(0, 5).map((task) => el('li', {}, el('span', { class: 'mini-dot', 'aria-hidden': 'true' }), el('span', { text: task.title })))));
      }
      if (hasFocus('habits') && day.habits.length > 0) {
        const openHabits = day.habits.filter((habit) => !habit.done);
        wrap.append(el('div', { class: 'chips' }, openHabits.length === 0 ? el('span', { class: 'chip ok-chip', text: 'Alle Boxen erledigt' }) : openHabits.map((habit) => el('span', { class: 'chip', text: `○ ${habit.name}` }))));
      }
      wrap.append(el('div', { class: 'form-actions' }, el('button', { type: 'button', class: 'btn ghost small-btn', onclick: () => showTab('day') }, 'Zum Tag →')));
    }

    if (hasFocus('tasks')) {
      const tasksDone = week.days.reduce((sum, entry) => sum + entry.tasksDone, 0);
      const tasksTotal = week.days.reduce((sum, entry) => sum + entry.tasksTotal, 0);
      clear($('start-tasks-chart'), barChart(week.days.map((entry) => entry.tasksDone), (value) => `${value}`, 'Erledigte Aufgaben pro Tag'));
      $('start-tasks-chart').append(el('p', { class: 'chart-note muted small', text: `Diese Woche: ${tasksDone} von ${tasksTotal} Aufgaben erledigt.` }));
    }

    if (hasFocus('sleep')) {
      clear($('start-sleep-chart'), barChart(week.days.map((entry) => entry.sleepMinutes), fmtCompact, 'Schlaf pro Nacht in Stunden und Minuten'));
      $('start-sleep-chart').append(el('p', { class: 'chart-note muted small', text: week.averages.avgSleepMinutes == null ? 'Noch keine Schlafdaten in dieser Woche.' : `Ø Schlaf diese Woche: ${fmtDuration(week.averages.avgSleepMinutes)}` }));
    }

    if (hasFocus('health')) {
      const wrap = clear($('start-health'));
      wrap.append(el('p', { class: 'chart-label', text: `Schritte · gesamt ${fmtNum(week.averages.stepsTotal, 0)}` }), barChart(week.days.map((entry) => entry.steps ?? null), fmtK, 'Schritte pro Tag'));
      wrap.append(el('p', { class: 'chart-label', text: `Wasser · gesamt ${fmtLiters(week.averages.waterMlTotal)}` }), barChart(week.days.map((entry) => entry.waterMl ?? null), fmtLiters, 'Wasser pro Tag'));
    }

    if (hasFocus('checkin')) {
      clear($('start-mood-chart'), lineChart(mental ? mental.entries : []));
    }

    if (hasFocus('habits')) {
      const wrap = clear($('start-habits'));
      if (!week.habits.length) {
        wrap.append(el('p', { class: 'muted small', text: 'Noch keine Tages-Boxen angelegt.' }));
      } else {
        const list = el('div', { class: 'habit-rings' }, week.habits.slice(0, 6).map((habit) => el('div', { class: 'habit-ring-row' },
          ringSvg(habit.doneThisWeek / 7, 58, 6),
          el('div', { class: 'habit-ring-meta' },
            el('strong', { text: habit.name }),
            el('span', { class: 'muted small', text: habit.currentStreak > 0 ? `🔥 ${habit.currentStreak} ${habit.currentStreak === 1 ? 'Tag' : 'Tage'} Streak · ${habit.doneThisWeek}/7 diese Woche` : `${habit.doneThisWeek}/7 diese Woche` })))));
        wrap.append(list);
        if (week.habits.length > 6) wrap.append(el('p', { class: 'muted small', text: `+ ${week.habits.length - 6} weitere Boxen` }));
      }
    }

    if (hasFocus('ai')) {
      $('start-ai-status').textContent = aiStatus ? (aiStatus.available ? `Bereit · ${aiStatus.model}` : (aiStatus.message || 'Nicht verfügbar')) : 'Status wird beim Öffnen geprüft.';
    }
  }

  // ---------- TAG ----------
  async function loadDay() {
    const date = state.day;
    $('day-date').value = date;
    try {
      const data = await api(`/api/day/${date}`);
      renderTasks(data.tasks);
      renderHabits(data.habits);
      renderSleepCard(data.sleep);
      renderHealthForm(data.health);
      renderCheckin(data.checkin);
    } catch (err) { showError(err); }
  }

  function renderTasks(tasks) {
    const list = clear($('task-list'));
    $('task-empty').hidden = tasks.length > 0;
    for (const task of tasks) {
      const toggle = el('button', {
        type: 'button', class: `check ${task.done ? 'on' : ''}`, 'aria-pressed': String(task.done),
        'aria-label': task.done ? 'Als offen markieren' : 'Als erledigt markieren',
        onclick: async () => {
          try { await api(`/api/tasks/${task.id}`, { method: 'PATCH', body: { done: !task.done } }); await loadDay(); }
          catch (err) { showError(err); }
        },
      }, task.done ? '✓' : '');
      const remove = el('button', {
        type: 'button', class: 'icon-btn subtle', 'aria-label': 'Aufgabe löschen', title: 'Löschen',
        onclick: async () => {
          try { await api(`/api/tasks/${task.id}`, { method: 'DELETE' }); await loadDay(); }
          catch (err) { showError(err); }
        },
      }, '×');
      list.append(el('li', { class: `task ${task.done ? 'done' : ''}` }, toggle, el('span', { class: 'task-title', text: task.title }), remove));
    }
  }

  function renderHabits(habits) {
    const wrap = clear($('habit-list'));
    $('habit-empty').hidden = habits.length > 0;
    for (const habit of habits) {
      wrap.append(el('div', { class: 'habit' },
        el('button', {
          type: 'button', class: `check ${habit.done ? 'on' : ''}`, 'aria-pressed': String(habit.done),
          'aria-label': `${habit.name}: ${habit.done ? 'erledigt' : 'offen'}`,
          onclick: async () => {
            try { await api(`/api/habits/${habit.habitId}/log`, { method: 'PUT', body: { date: state.day, done: !habit.done } }); await loadDay(); }
            catch (err) { showError(err); }
          },
        }, habit.done ? '✓' : ''),
        el('span', { class: `habit-name ${habit.done ? 'done' : ''}`, text: habit.name }),
        el('button', {
          type: 'button', class: 'icon-btn subtle', 'aria-label': `Box ${habit.name} löschen`, title: 'Box löschen',
          onclick: async () => {
            if (!window.confirm(`Box „${habit.name}“ mit allen Häkchen löschen?`)) return;
            try { await api(`/api/habits/${habit.habitId}`, { method: 'DELETE' }); await loadDay(); }
            catch (err) { showError(err); }
          },
        }, '×')));
    }
  }

  function renderSleepCard(sleep) {
    const wrap = clear($('sleep-card'));
    if (!sleep) {
      wrap.append(el('p', { class: 'muted small', text: 'Noch kein Schlaf für diesen Tag eingetragen. Manuell eintragen unter „Import“.' }));
      return;
    }
    const stages = [];
    if (sleep.awakeMinutes != null) stages.push(['Wach', sleep.awakeMinutes]);
    if (sleep.coreMinutes != null) stages.push(['Kern', sleep.coreMinutes]);
    if (sleep.remMinutes != null) stages.push(['REM', sleep.remMinutes]);
    if (sleep.deepMinutes != null) stages.push(['Tief', sleep.deepMinutes]);
    wrap.append(el('div', { class: 'sleep-main' },
      el('strong', { class: 'big', text: fmtDuration(sleep.durationMinutes) }),
      el('span', { class: 'pill', text: sourceLabel(sleep.source) })));
    wrap.append(stages.length
      ? el('div', { class: 'chips' }, stages.map(([name, min]) => el('span', { class: 'chip', text: `${name} ${min} min` })))
      : el('p', { class: 'muted small', text: 'Keine Schlafphasen angegeben.' }));
  }

  const HEALTH_FIELDS = [
    ['steps', 'health-steps', 'int'],
    ['waterMl', 'health-water', 'int'],
    ['activeMinutes', 'health-active', 'int'],
    ['restingHr', 'health-rhr', 'int'],
    ['weightKg', 'health-weight', 'float'],
  ];
  const hasAnyHealth = (h) => HEALTH_FIELDS.some(([key]) => h[key] != null);

  function renderHealthForm(health) {
    state.healthBaseline = {};
    for (const [key, id] of HEALTH_FIELDS) {
      state.healthBaseline[key] = health[key] == null ? null : health[key];
      $(id).value = health[key] == null ? '' : String(health[key]);
    }
    $('health-note').textContent = hasAnyHealth(health)
      ? 'Import- und manuelle Werte werden pro Tag zusammengeführt.'
      : 'Noch keine Werte für diesen Tag.';
  }

  function readHealthInputs() {
    const out = {};
    for (const [key, id, kind] of HEALTH_FIELDS) {
      const raw = $(id).value.trim();
      out[key] = raw === '' ? null : (kind === 'int' ? Math.round(Number(raw)) : Number(raw));
    }
    return out;
  }

  function healthDiff() {
    const current = readHealthInputs();
    const base = state.healthBaseline || {};
    const payload = {};
    for (const [key] of HEALTH_FIELDS) {
      const value = current[key];
      const before = base[key] == null ? null : base[key];
      if (value !== null && value !== before) payload[key] = value;
    }
    return payload;
  }

  // ---------- Check-in ----------
  const SCALES = [
    { key: 'mood', title: 'Stimmung', hint: '1 = niedrig · 5 = hoch' },
    { key: 'energy', title: 'Energie', hint: '1 = erschöpft · 5 = voll' },
    { key: 'stress', title: 'Stress', hint: '1 = entspannt · 5 = sehr gestresst' },
  ];
  const scaleNodes = {};

  function buildCheckinScales() {
    const wrap = clear($('checkin-scales'));
    for (const scale of SCALES) {
      scaleNodes[scale.key] = [];
      const dots = el('div', { class: 'scale', role: 'group', 'aria-label': scale.title });
      for (let value = 1; value <= 5; value++) {
        const button = el('button', {
          type: 'button', class: 'dot', 'aria-pressed': 'false', 'aria-label': `${scale.title} ${value}`, text: String(value),
          onclick: () => { state.selected[scale.key] = value; paintScales(); },
        });
        scaleNodes[scale.key].push(button);
        dots.append(button);
      }
      wrap.append(el('div', { class: 'scale-row' },
        el('div', {}, el('strong', { text: scale.title }), el('div', { class: 'muted small', text: scale.hint })),
        dots));
    }
  }

  function paintScales() {
    for (const scale of SCALES) {
      scaleNodes[scale.key].forEach((button, index) => {
        const on = state.selected[scale.key] === index + 1;
        button.classList.toggle('on', on);
        button.setAttribute('aria-pressed', String(on));
      });
    }
  }

  function renderCheckin(checkin) {
    state.selected = { mood: checkin?.mood ?? null, energy: checkin?.energy ?? null, stress: checkin?.stress ?? null };
    paintScales();
    $('checkin-reflection').value = checkin?.reflection ?? '';
    $('checkin-note').textContent = checkin ? 'Check-in vorhanden – Speichern überschreibt.' : 'Noch kein Check-in für diesen Tag.';
  }

  // ---------- WOCHE ----------
  async function loadWeek() {
    const start = state.weekStart;
    const endDate = strToDate(addDays(start, 6));
    $('week-label').textContent = `${fmtDateShort(start)} – ${pad(endDate.getDate())}.${pad(endDate.getMonth() + 1)}.${endDate.getFullYear()}`;
    try {
      const week = await api(`/api/week/${start}`);
      renderWeek(week);
    } catch (err) { showError(err); }
  }

  function tile(label, value) {
    return el('div', { class: 'tile' }, el('span', { class: 'tile-label', text: label }), el('strong', { class: 'tile-value', text: value }));
  }

  function barChart(values, format, label) {
    const width = 280, height = 128, top = 16, bottom = 20, left = 4;
    const innerW = width - left * 2;
    const innerH = height - top - bottom;
    const max = Math.max(1, ...values.map((value) => value || 0));
    const slot = innerW / 7;
    const barW = Math.min(26, slot - 8);
    const root = svg('svg', { viewBox: `0 0 ${width} ${height}`, class: 'bar-chart', role: 'img', 'aria-label': label });
    root.append(svg('line', { x1: left, y1: top + innerH, x2: width - left, y2: top + innerH, class: 'bar-axis' }));
    values.forEach((value, index) => {
      const cx = left + slot * index + slot / 2;
      const barHeight = Math.max(0, ((value || 0) / max) * innerH);
      const x = cx - barW / 2;
      const y = top + innerH - barHeight;
      const group = svg('g');
      if (value != null && value > 0) group.append(svg('rect', { x, y, width: barW, height: barHeight, rx: 3, class: 'bar' }));
      else group.append(svg('rect', { x, y: top + innerH - 2, width: barW, height: 2, rx: 1, class: 'bar empty' }));
      group.append(svg('title', {}, `${WEEKDAYS[index]}: ${value == null ? 'keine Daten' : format(value)}`));
      group.append(svg('text', { x: cx, y: Math.max(10, y - 4), 'text-anchor': 'middle', class: 'bar-value' }, value == null ? '–' : format(value)));
      group.append(svg('text', { x: cx, y: height - 5, 'text-anchor': 'middle', class: 'bar-day' }, WEEKDAYS[index]));
      root.append(group);
    });
    return root;
  }

  function renderWeek(week) {
    const days = week.days;
    const avg = week.averages;
    const tasksDone = days.reduce((sum, day) => sum + day.tasksDone, 0);
    const tasksTotal = days.reduce((sum, day) => sum + day.tasksTotal, 0);
    const tiles = [];
    if (hasFocus('tasks')) tiles.push(tile('Aufgaben', `${tasksDone}/${tasksTotal}`));
    if (hasFocus('sleep')) tiles.push(tile('Ø Schlaf', fmtDuration(avg.avgSleepMinutes)));
    if (hasFocus('checkin')) {
      tiles.push(tile('Ø Stimmung', fmtNum(avg.avgMood, 1)), tile('Ø Energie', fmtNum(avg.avgEnergy, 1)));
    }
    if (hasFocus('health')) {
      tiles.push(tile('Schritte gesamt', fmtNum(avg.stepsTotal, 0)), tile('Wasser gesamt', fmtLiters(avg.waterMlTotal)), tile('Bewegung gesamt', `${fmtNum(avg.activeMinutesTotal, 0)} min`), tile('Ø Ruhepuls', avg.avgRestingHr == null ? '–' : `${fmtNum(avg.avgRestingHr, 0)} /min`), tile('Ø Gewicht', avg.avgWeightKg == null ? '–' : `${fmtNum(avg.avgWeightKg, 1)} kg`));
    }
    clear($('week-tiles'), tiles);
    $('week-tiles').hidden = tiles.length === 0;

    // Boxen-Matrix
    const table = clear($('habit-matrix'));
    $('habit-matrix-empty').hidden = week.habits.length > 0;
    if (week.habits.length > 0) {
      const head = el('tr', {}, el('th', { text: 'Box' }), days.map((day) => el('th', { text: WEEKDAYS[strToDate(day.date).getDay() === 0 ? 6 : strToDate(day.date).getDay() - 1] })), el('th', { text: 'Streak' }), el('th', { text: 'Woche' }));
      table.append(el('thead', {}, head));
      const body = el('tbody');
      for (const habit of week.habits) {
        const cells = days.map((day) => el('td', { class: day.doneHabitIds.includes(habit.habitId) ? 'cell-done' : 'cell-open', text: day.doneHabitIds.includes(habit.habitId) ? '✓' : '·' }));
        body.append(el('tr', {}, el('th', { class: 'row-head', text: habit.name }), cells, el('td', { class: 'num', text: `${habit.currentStreak} T` }), el('td', { class: 'num', text: `${habit.doneThisWeek}/7` })));
      }
      table.append(body);
    }

    // Diagramme
    clear($('chart-sleep')).append(barChart(days.map((day) => day.sleepMinutes), fmtCompact, 'Schlaf pro Nacht in Stunden und Minuten'));
    clear($('chart-steps')).append(barChart(days.map((day) => day.steps ?? null), fmtK, 'Schritte pro Tag'));
    clear($('chart-water')).append(barChart(days.map((day) => day.waterMl ?? null), fmtLiters, 'Wasser pro Tag'));

    // Offene Aufgaben
    const openList = clear($('week-open-tasks'));
    $('week-open-empty').hidden = week.openTasks.length > 0;
    for (const task of week.openTasks) {
      const toggle = el('button', {
        type: 'button', class: 'check', 'aria-pressed': 'false', 'aria-label': `${task.title} als erledigt markieren`,
        onclick: async () => {
          try { await api(`/api/tasks/${task.id}`, { method: 'PATCH', body: { done: true } }); await loadWeek(); }
          catch (err) { showError(err); }
        },
      }, '');
      openList.append(el('li', { class: 'task' }, toggle, el('span', { class: 'task-date muted small', text: fmtDateShort(task.date) }), el('span', { class: 'task-title', text: task.title })));
    }
  }

  // ---------- MENTAL ----------
  async function loadMental() {
    try {
      const report = await api('/api/mental?days=30');
      renderTrend(report.trend);
      renderMentalHistory(report.entries);
    } catch (err) { showError(err); }
  }

  function renderTrend(trend) {
    const wrap = clear($('trend-card'));
    if (!trend || trend.daysWithSleep === 0) {
      wrap.append(el('p', { class: 'muted small', text: 'Noch zu wenige Daten. Sobald Check-ins und Schlafdaten für dieselben Tage vorliegen, erscheint hier der Vergleich.' }));
      return;
    }
    wrap.append(el('p', { class: 'muted small', text: `Vergleich um deinen Schlaf-Schnitt von ${fmtDuration(trend.averageSleepMinutes)} (${trend.daysWithSleep} Tage mit Schlaf und Check-in).` }));
    if (trend.belowCount === 0 || trend.aboveCount === 0) {
      wrap.append(el('p', { class: 'muted small', text: 'Für einen Vergleich braucht es mindestens zwei Nächte – eine kürzer, eine länger als der Schnitt.' }));
      return;
    }
    const row = (title, count, mood, energy) => el('div', { class: 'trend-row' },
      el('div', {}, el('strong', { text: title }), el('div', { class: 'muted small', text: `${count} ${count === 1 ? 'Tag' : 'Tage'}` })),
      el('div', { class: 'trend-values' }, el('span', { text: `Stimmung Ø ${fmtNum(mood, 1)}` }), el('span', { text: `Energie Ø ${fmtNum(energy, 1)}` })));
    wrap.append(
      row('Kürzer als dein Schnitt', trend.belowCount, trend.avgMoodBelow, trend.avgEnergyBelow),
      row('Länger oder gleich', trend.aboveCount, trend.avgMoodAbove, trend.avgEnergyAbove),
      el('p', { class: 'muted small', text: 'Nur ein persönlicher Vergleich, keine medizinische Aussage.' }));
  }

  function renderMentalHistory(entries) {
    const wrap = clear($('mental-history'));
    if (entries.length === 0) {
      wrap.append(el('p', { class: 'muted small', text: 'Noch keine Check-ins in den letzten 30 Tagen.' }));
      return;
    }
    for (const entry of [...entries].reverse()) {
      const row = el('article', { class: 'history-item' },
        el('div', { class: 'history-head' },
          el('strong', { text: fmtDateShort(entry.date) }),
          el('span', { class: 'muted small', text: `Schlaf ${fmtDuration(entry.sleepMinutes)}` })),
        el('div', { class: 'chips' },
          el('span', { class: 'chip', text: `Stimmung ${entry.mood}/5` }),
          el('span', { class: 'chip', text: `Energie ${entry.energy}/5` }),
          el('span', { class: 'chip', text: `Stress ${entry.stress}/5` })));
      if (entry.reflection) row.append(el('p', { class: 'history-text', text: entry.reflection }));
      wrap.append(row);
    }
  }

  // ---------- KI ----------
  const AI_HISTORY_LIMIT = 12;

  function aiBubble(role, text) {
    return el('div', { class: `ai-msg ${role}` },
      el('span', { class: 'ai-role', text: role === 'assistant' ? 'KI' : 'Du' }),
      el('div', { class: 'ai-text', text }));
  }

  function renderAiLog() {
    const log = clear($('ai-log'));
    $('ai-empty').hidden = state.ai.messages.length > 0;
    for (const message of state.ai.messages) log.append(aiBubble(message.role, message.content));
    log.scrollTop = log.scrollHeight;
  }

  function setAiBusy(busy) {
    state.ai.busy = busy;
    const blocked = busy || !state.ai.available;
    $('ai-send').disabled = blocked;
    $('ai-briefing').disabled = blocked;
    $('ai-week').disabled = blocked;
    $('ai-input').disabled = blocked;
    $('ai-refresh').disabled = busy;
    $('ai-note').textContent = busy ? 'Lokale KI denkt nach …' : '';
  }

  async function loadAiStatus() {
    const statusNode = $('ai-status');
    clear(statusNode, 'Prüfe lokale KI …');
    statusNode.className = 'ai-status muted small';
    state.ai.available = false;
    setAiBusy(state.ai.busy);
    try {
      const status = await api('/api/ai/status');
      clear(statusNode);
      if (status.available) {
        state.ai.available = true;
        statusNode.className = 'ai-status ok small';
        statusNode.append(el('strong', { text: 'Bereit' }), ` – Modell ${status.model || '–'} über Ollama auf diesem PC.`);
      } else {
        statusNode.className = 'ai-status error small';
        statusNode.append(el('strong', { text: 'Nicht verfügbar' }), status.message ? ` – ${status.message}` : '.');
      }
    } catch (err) {
      clear(statusNode, err instanceof Error ? err.message : 'KI-Status nicht erreichbar.');
      statusNode.className = 'ai-status error small';
    }
    setAiBusy(state.ai.busy);
    if (state.ai.available && state.ai.pendingBriefing && state.tab === 'ai') {
      state.ai.pendingBriefing = false;
      askAi(BRIEFING_PROMPT);
    }
  }

  function resetAiConversation(notify = false) {
    state.ai.messages = [];
    renderAiLog();
    if (notify) toast('Gespräch geleert.');
  }

  async function askAi(text) {
    const content = text.trim();
    if (!content || state.ai.busy) return;
    if (!state.ai.available) { toast('Lokale KI ist nicht verfügbar. Prüfe Ollama und den Status.', true); return; }
    if (content.length > 2000) { toast('Die Frage ist zu lang (maximal 2000 Zeichen).', true); return; }

    state.ai.messages.push({ role: 'user', content });
    let outgoing = state.ai.messages.slice(-AI_HISTORY_LIMIT);
    if (outgoing[0] && outgoing[0].role !== 'user') outgoing = outgoing.slice(1);

    setAiBusy(true);
    renderAiLog();
    const log = $('ai-log');
    const pending = el('div', { class: 'ai-msg assistant pending', text: 'Denkt nach …' });
    log.append(pending);
    log.scrollTop = log.scrollHeight;

    try {
      const res = await api('/api/ai/chat', { method: 'POST', body: { date: state.ai.date, messages: outgoing } });
      state.ai.messages.push({ role: 'assistant', content: res.answer });
      pending.remove();
      renderAiLog();
    } catch (err) {
      pending.classList.remove('pending');
      pending.classList.add('error');
      pending.textContent = err instanceof Error ? err.message : 'Die lokale KI hat nicht geantwortet.';
      log.scrollTop = log.scrollHeight;
    } finally {
      setAiBusy(false);
    }
  }

  // ---------- SETUP ----------
  const SAMPLE_JSON = {
    date: '2026-12-29',
    durationMinutes: 455,
    awakeMinutes: 20,
    coreMinutes: 240,
    remMinutes: 95,
    deepMinutes: 100,
    source: 'apple-watch',
    steps: 8120,
    activeMinutes: 42,
    restingHr: 58,
    weightKg: 74.5,
  };

  function initSetup() {
    $('sample-json').textContent = JSON.stringify(SAMPLE_JSON, null, 2);
    $('sample-hint').textContent = 'Pflicht sind date und durationMinutes; alle anderen Felder sind optional.';
    $('sleep-date').value = state.day;
  }

  // ---------- Navigation ----------
  function showTab(tab) {
    state.tab = tab;
    for (const name of ['start', 'day', 'week', 'mental', 'ai', 'setup', 'profile']) {
      const view = $(`view-${name}`);
      if (view) view.hidden = name !== tab;
      const button = $(`tab-${name}`);
      if (button) button.classList.toggle('active', name === tab);
    }
    if (tab === 'start') loadStart();
    else if (tab === 'day') loadDay();
    else if (tab === 'week') loadWeek();
    else if (tab === 'mental') loadMental();
    else if (tab === 'ai') loadAiStatus();
    else if (tab === 'profile') renderProfile();
    else { $('sleep-date').value = state.day; }
    window.scrollTo(0, 0);
  }

  function bindEvents() {
    document.querySelectorAll('.tabbar button').forEach((button) => {
      button.addEventListener('click', () => showTab(button.dataset.tab));
    });

    // Anmeldung
    $('auth-form').addEventListener('submit', submitAuth);
    $('auth-toggle').addEventListener('click', toggleAuthMode);
    $('onboarding-logout').addEventListener('click', () => { logout(); });

    // Profil / Shell
    $('profile-btn').addEventListener('click', () => showTab('profile'));
    $('profile-form').addEventListener('submit', saveProfile);
    $('profile-back').addEventListener('click', () => showTab('start'));
    $('profile-logout').addEventListener('click', () => { logout(); });
    $('day-focus-edit').addEventListener('click', () => showTab('profile'));

    // Dashboard
    $('start-ai-briefing').addEventListener('click', () => {
      state.ai.date = todayStr();
      state.ai.messages = [];
      state.ai.pendingBriefing = true;
      renderAiLog();
      showTab('ai');
    });

    $('day-prev').addEventListener('click', () => { state.day = addDays(state.day, -1); loadDay(); });
    $('day-next').addEventListener('click', () => { state.day = addDays(state.day, 1); loadDay(); });
    $('day-date').addEventListener('change', (event) => { if (event.target.value) { state.day = event.target.value; loadDay(); } });
    $('day-today').addEventListener('click', () => { state.day = todayStr(); loadDay(); });

    $('task-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const input = $('task-input');
      const title = input.value.trim();
      if (!title) return;
      try { await api('/api/tasks', { method: 'POST', body: { date: state.day, title } }); input.value = ''; await loadDay(); }
      catch (err) { showError(err); }
    });

    $('habit-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const input = $('habit-input');
      const name = input.value.trim();
      if (!name) return;
      try { await api('/api/habits', { method: 'POST', body: { name } }); input.value = ''; await loadDay(); }
      catch (err) { showError(err); }
    });

    $('health-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const payload = healthDiff();
      if (Object.keys(payload).length === 0) { toast('Keine Änderung zum Speichern.'); return; }
      try {
        await api(`/api/health/${state.day}`, { method: 'PUT', body: payload });
        toast('Health gespeichert.');
        await loadDay();
      } catch (err) { showError(err); }
    });

    $('water-plus').addEventListener('click', async () => {
      const current = Number($('health-water').value || 0);
      const next = Math.max(0, Math.round(current + 250));
      try {
        await api(`/api/health/${state.day}`, { method: 'PUT', body: { waterMl: next } });
        toast(`Wasser: ${fmtNum(next, 0)} ml`);
        await loadDay();
      } catch (err) { showError(err); }
    });

    $('checkin-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const { mood, energy, stress } = state.selected;
      if (!mood || !energy || !stress) { toast('Bitte Stimmung, Energie und Stress (1–5) wählen.', true); return; }
      try {
        await api(`/api/checkins/${state.day}`, { method: 'PUT', body: { mood, energy, stress, reflection: $('checkin-reflection').value } });
        toast('Check-in gespeichert.');
        await loadDay();
      } catch (err) { showError(err); }
    });

    $('week-prev').addEventListener('click', () => { state.weekStart = addDays(state.weekStart, -7); loadWeek(); });
    $('week-next').addEventListener('click', () => { state.weekStart = addDays(state.weekStart, 7); loadWeek(); });
    $('week-current').addEventListener('click', () => { state.weekStart = mondayOf(todayStr()); loadWeek(); });

    $('ai-form').addEventListener('submit', (event) => {
      event.preventDefault();
      const input = $('ai-input');
      const text = input.value.trim();
      if (!text) return;
      input.value = '';
      askAi(text);
    });
    $('ai-briefing').addEventListener('click', () => askAi(BRIEFING_PROMPT));
    $('ai-week').addEventListener('click', () => askAi(WEEK_PROMPT));
    $('ai-clear').addEventListener('click', () => resetAiConversation(true));
    $('ai-refresh').addEventListener('click', () => loadAiStatus());
    $('ai-date').addEventListener('change', (event) => {
      state.ai.date = event.target.value || todayStr();
      state.ai.messages = [];
      renderAiLog();
    });

    $('xml-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const file = $('xml-file').files[0];
      if (!file) return;
      const result = $('xml-result');
      result.hidden = false;
      if (file.size > 8 * 1024 * 1024) {
        result.textContent = `Die Datei ist ${(file.size / 1024 / 1024).toLocaleString('de-DE', { maximumFractionDigits: 1 })} MB groß. Das Standard-Limit liegt bei 8 MB – der Server lehnt sie wahrscheinlich mit 413 ab. Tipp: Limit über DAILY_PLANNER_MAX_XML_MB erhöhen.`;
        return;
      }
      result.textContent = 'Lade hoch und werte aus …';
      try {
        const res = await fetch('/api/sleep/import-xml', {
          method: 'POST',
          headers: { 'Content-Type': 'application/xml', 'X-Import-Token': $('xml-token').value },
          body: file,
        });
        const data = await res.json().catch(() => null);
        if (!res.ok) throw new Error((data && data.error) || `Upload fehlgeschlagen (${res.status})`);
        result.textContent = `Fertig: ${data.sleepDays} Schlaf-Tage (${data.sleepUpdated} aktualisiert), ${data.healthDays} Health-Tage (${data.healthUpdated} aktualisiert), ${data.skippedRecords} Records übersprungen.`;
      } catch (err) {
        result.textContent = err instanceof Error ? err.message : 'Upload fehlgeschlagen.';
      }
    });

    $('sleep-manual-form').addEventListener('submit', async (event) => {
      event.preventDefault();
      const date = $('sleep-date').value;
      const hours = Number($('sleep-hours').value || 0);
      const minutes = Number($('sleep-minutes').value || 0);
      const duration = Math.round(hours * 60 + minutes);
      if (!date || duration < 1) { toast('Bitte Datum und Dauer größer 0 angeben.', true); return; }
      try {
        await api('/api/sleep/manual', { method: 'POST', body: { date, durationMinutes: duration } });
        $('sleep-manual-note').textContent = `Schlaf für ${date} gespeichert (${fmtDuration(duration)}).`;
        toast('Schlaf gespeichert.');
        if (state.day === date) await loadDay();
      } catch (err) { showError(err); }
    });
  }

  function init() {
    buildCheckinScales();
    initSetup();
    $('ai-date').value = state.ai.date;
    initThemeWatcher();
    applyDefaultAppearance();
    bindEvents();
    bootSession();
    if ('serviceWorker' in navigator) {
      window.addEventListener('load', () => {
        navigator.serviceWorker.register('/sw.js').catch((err) => console.warn('Service Worker nicht registriert:', err));
      });
    }
  }

  document.addEventListener('DOMContentLoaded', init);
})();
