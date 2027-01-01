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
    if (!res.ok) throw new Error((data && data.error) || `Anfrage fehlgeschlagen (${res.status})`);
    return data;
  }

  const SOURCE_LABELS = { 'apple-watch': 'Apple Watch / Kurzbefehl', manual: 'Manuell', 'apple-health-xml': 'export.xml' };
  const sourceLabel = (source) => SOURCE_LABELS[source] || source;

  // ---------- State ----------
  const state = {
    tab: 'day',
    day: todayStr(),
    weekStart: mondayOf(todayStr()),
    selected: { mood: null, energy: null, stress: null },
    healthBaseline: {},
    ai: { date: todayStr(), messages: [], busy: false, available: false },
  };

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
    clear($('week-tiles'),
      tile('Ø Schlaf', fmtDuration(avg.avgSleepMinutes)),
      tile('Ø Stimmung', fmtNum(avg.avgMood, 1)),
      tile('Ø Energie', fmtNum(avg.avgEnergy, 1)),
      tile('Aufgaben', `${tasksDone}/${tasksTotal}`),
      tile('Schritte gesamt', fmtNum(avg.stepsTotal, 0)),
      tile('Wasser gesamt', fmtLiters(avg.waterMlTotal)),
      tile('Bewegung gesamt', `${fmtNum(avg.activeMinutesTotal, 0)} min`),
      tile('Ø Ruhepuls', avg.avgRestingHr == null ? '–' : `${fmtNum(avg.avgRestingHr, 0)} /min`),
      tile('Ø Gewicht', avg.avgWeightKg == null ? '–' : `${fmtNum(avg.avgWeightKg, 1)} kg`));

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
    for (const name of ['day', 'week', 'mental', 'ai', 'setup']) {
      $(`view-${name}`).hidden = name !== tab;
      $(`tab-${name}`).classList.toggle('active', name === tab);
    }
    if (tab === 'day') loadDay();
    else if (tab === 'week') loadWeek();
    else if (tab === 'mental') loadMental();
    else if (tab === 'ai') loadAiStatus();
    else { $('sleep-date').value = state.day; }
  }

  function bindEvents() {
    document.querySelectorAll('.tabbar button').forEach((button) => {
      button.addEventListener('click', () => showTab(button.dataset.tab));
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
    $('ai-briefing').addEventListener('click', () => askAi('Erstelle ein kurzes Tages-Briefing für den gewählten Tag: Was steht an, was ist erledigt, und was sind 1 bis 3 konkrete nächste Schritte?'));
    $('ai-week').addEventListener('click', () => askAi('Erstelle einen Wochen-Rückblick für die angezeigte Woche: Nenne Muster bei Schlaf, Aufgaben, Boxen und Stimmung und gib 1 bis 3 realistische Vorschläge für die nächste Woche.'));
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
    bindEvents();
    loadDay();
    if ('serviceWorker' in navigator) {
      window.addEventListener('load', () => {
        navigator.serviceWorker.register('/sw.js').catch((err) => console.warn('Service Worker nicht registriert:', err));
      });
    }
  }

  document.addEventListener('DOMContentLoaded', init);
})();
