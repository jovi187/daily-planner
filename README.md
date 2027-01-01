# daily-planner

**Lokaler Daily Planner als desktop-first Life Tracker (PWA) mit eigenen Konten, Kennenlern-Onboarding, persönlichem Dashboard, Tagebuch mit Schreibimpulsen, erweitertem Mental-Zentrum (Gefühle, Dankbarkeit, Lebensrad, Atem-Pause), Tages-Aufgaben, abhakbaren Tages-Boxen, Tag- und Wochenansicht, Apple-Watch-Schlafimport mit Health-Tracker sowie lokalem KI-Coach über Ollama.**

> **KI-Hinweis:** Bauart `KI-Agent-Workflow`. Idee, Aufgabenstellung, Prompt-Steuerung und Prüfung: Jonas Jovanovic. Code, Tests und Dokumentation: KI-generiert mit Freebuff und geprüft.

Persönliches Tagebuch- und Wohlfühl-Tracking – **kein Medizinprodukt**, keine Diagnose, keine Therapie und kein Ersatz für ärztlichen Rat. In akuten Krisen gilt: Notruf 112 oder lokale Krisenhilfe.

`[PLATZHALTER: Demo-GIF]`

## Architektur in 5 Zeilen

- `src/DailyPlanner.Core`: Modelle, Validierung, Journaling (`Journaling.cs`: `MoodCatalog`, `CheckinValidator`, `JournalValidator`, `JournalStatsBuilder`, Lebensrad-Katalog/-Validator), Apple-Health-XML-Parser (`AppleHealthXmlParser`), Auswertung (`PlannerStats`), KI-Coach (`AiCoach`) und SQLite-Speicher (`PlannerStore`, `Microsoft.Data.Sqlite`). In `Accounts.cs` liegen lokale Konten, Sitzungen und Profile (`AuthStore`) sowie die Zuordnung je Konto zu einer eigenen Planner-Datei (`UserStoreProvider`, inkl. Übernahme einer alten `daily-planner.db`).
- `src/DailyPlanner.Api`: .NET 9 Minimal API mit Konten-Endpunkten (Session-Cookie), geschützten Daten-Endpunkten (inkl. Journal, Lebensrad und KI mit Tagebuchbezug), Import-Token-Schutz und Ausliefern der PWA aus `wwwroot/`.
- `wwwroot/`: reines HTML/CSS/JS ohne Build-Tool, ohne externe CDNs und ohne `innerHTML` mit Nutzereingaben; Manifest, Icons und Service Worker cachen nur die statische App-Shell, nie `/api/`-Antworten.
- `tests/DailyPlanner.Core.Tests`: xUnit-Tests (Validierung, Token-Schutz, Upserts, XML-Aggregation mit Inline-XML, Wochen-Streaks/Durchschnitte, Demo-Seed, Konten/Sitzungen/Profile, Konto-Isolation, Legacy-Übernahme, Journal/Lebensrad/Check-in-Erweiterung/KI-Kontext).
- Lokal, kostenlos, ohne Cloud und ohne API-Schlüssel; Laufzeitdaten liegen nur im Datenordner (Standard `runtime-data/`, per `.gitignore` ausgeschlossen).

## Was die App kann

- **Desktop-first Oberfläche:** Sidebar mit Navigation (Start, Tag, Woche, Journal, Mental, KI-Coach, Import) und Profil-Konto unten, oben eine Kopfleiste mit Bereich, Untertitel und Datum, dazu Bento-Kartenraster. Unter 900 px klappt die Sidebar zu einer schmalen Kopfzeile um, die Navigation wird zur festen unteren Leiste. Anmeldung und Onboarding sind als zweigeteilte Flächen gestaltet.
- **Konto & Anmeldung:** Registrieren und Anmelden mit Benutzername (3–32 Zeichen: Buchstaben, Ziffern, `.`, `_`, `-`) und Passwort (8–200 Zeichen). Konten, Sitzungen und Profile liegen in `accounts.db`; jede Person hat ihre eigene Planner-Datei `users/user-<id>.db`. Es gibt kein E-Mail-Konto und keine Passwort-Zurücksetzung.
- **Kennenlernen (Onboarding):** 4 Schritte (Name, Ziel, Bereiche, Look mit Live-Vorschau). Ausgeblendete Bereiche verschwinden aus Start, Tag und Woche; **Tagebuch, Mental-Zentrum, Lebensrad und Atem-Pause sind immer verfügbar**. Der KI-Tab erscheint nur, wenn der Bereich `KI-Coach` aktiv ist.
- **Start-Dashboard:** Hero-Karte mit Begrüßung, Datum, Ziel, Fokus-Chips und Tageskennzahlen; „Heute im Fokus“ mit Ringen für Aufgaben, Tages-Boxen, Check-in und „Heute geschrieben“; Schnellnotiz „Gedanke festhalten“ (speichert als Tagebucheintrag mit Tag `notiz`); Liniendiagramm für Stimmung, Energie und Stress (letzte 14 Check-ins); Journal-Kurzstatistik mit 30-Tage-Heatmap; je nach Fokus Balkendiagramme/Karten für Aufgaben, Schlaf, Health und Boxen; KI-Karte mit „Tages-Briefing“ und „Tages-Reflexion“.
- **Journal:** Mehrere Einträge pro Tag mit Datum, optionalem Titel, Text (1–20.000 Zeichen), optionaler Stimmung (1–5), bis zu 8 Tags (kleingeschrieben, Buchstaben/Ziffern/`_`/`-`, je max. 24 Zeichen) und optionalem Schreibimpuls. 14 feste deutsche Impulse zum Durchblättern und Übernehmen, Zeichen-/Wortzähler, Stichwortsuche in Titel/Text/Tags (mit korrekt escaptem `%`, `_` und `\`), Bearbeiten, Löschen, „Weiterlesen“ und „Mit KI besprechen“. Journal-Statistik: Einträge gesamt, Einträge/Tage/Wörter der letzten 30 Tage, aktueller Schreib-Streak und 30-Tage-Heatmap.
- **Tag:** Aufgaben hinzufügen, abhaken, löschen; Tages-Boxen abhaken; Schlaf-Karte (Dauer, Phasen, Quelle); Health-Karte mit Schritten, Wasser inkl. `+250 ml`, Bewegung, optional Ruhepuls und Gewicht. **Erweiterter Check-in:** Stimmung, Energie, Stress (je 1–5, Pflicht), Antrieb und Ruhe (je 1–5, optional, per erneutem Tippen abwählbar), bis zu 5 von 16 Gefühlen, Dankbarkeit (max. 500 Zeichen) und Reflexion (max. 2.000 Zeichen).
- **Mental-Zentrum:** 30-Tage-Kennzahlen (Check-ins, Ø Stimmung/Energie/Stress/Antrieb/Ruhe), Liniendiagramm mit drei Reihen, Gefühls-Häufigkeiten als Balken, Vergleich Schlafdauer vs. Stimmung/Energie, Journal-Statistik mit Heatmap und Check-in-Verlauf mit Gefühlen und Dankbarkeit.
- **Lebensrad:** Sechs Lebensbereiche (Arbeit & Studium, Beziehungen & Soziales, Gesundheit & Energie, Lernen & Wachstum, Freizeit & Erholung, Sinn & Zufriedenheit) von 1 bis 10 bewerten. SVG-Spinnendiagramm mit Live-Vorschau beim Schieben, gestrichelter Vorgänger-Einschätzung und Speichern als Tages-Snapshot (Verlauf der letzten 6).
- **Atem-Pause:** Kleine Achtsamkeitsübung (4 s einatmen, 4 s halten, 6 s ausatmen) mit animiertem Kreis, Phasenanzeige und Rundenzähler; stoppt beim Tab-Wechsel. Kein Medizinprodukt.
- **Woche:** Kennzahlen-Kacheln passend zu den aktiven Bereichen, Mo–So-Matrix der Boxen mit Streak, Balkendiagramme für Schlaf, Schritte und Wasser, offene Aufgaben der Woche.
- **KI-Coach (lokal, optional):** Eigener Tab mit Status, Tages-Briefing, Tages-Reflexion, Wochen-Review, Tagebuch-Coaching und freiem Chat. „Mit KI besprechen“ bei einem Tagebucheintrag springt in den KI-Tab, zeigt einen Bezug-Chip und schickt die Eintrags-ID mit. Der Server baut den Kontext aus Aufgaben, Boxen, Schlaf, Health, Check-in (inkl. Antrieb, Ruhe, Gefühlen, Dankbarkeit), Wochenwerten, Schlaf-Stimmungs-Vergleich, Tagebuch-Auszügen (max. 8 der letzten 14 Tage, je 450 Zeichen), Statistik, Lebensrad und – falls gewählt – dem vollständigen fokussierten Eintrag (bis 3.500 Zeichen). Der Verlauf bleibt nur im Speicher der Seite (max. 12 Nachrichten werden gesendet).
- **Import/Setup:** Beispiel-JSON, Kurzanleitung iOS-Kurzbefehl, Upload für `export.xml` (mit Größenwarnung), manuelle Schlaf-Eingabe, JSON-Export (Version 1.1 inkl. Journal und Lebensrad).
- **Health-Zusammenführung pro Tag:** Quellen werden feldweise gemischt (Priorität `manual` > `apple-watch` > `apple-health-xml`); beim Schlaf wird pro Tag der zuletzt aktualisierte Eintrag angezeigt.

## Speicherung der Konten und Daten

- `accounts.db` (im Datenordner): `users` (Benutzername kleingeschrieben eindeutig, PBKDF2-HMAC-SHA256 mit 210.000 Iterationen, 16-Byte-Salz, 32-Byte-Hash), `sessions` (nur SHA-256-Hash des Tokens, 30 Tage gültig) und `profiles` (Anzeigename, Ziel, Bereiche, Akzent, Design, `onboarding_done`).
- `users/user-<id>.db`: je Konto eine eigene Planner-Datenbank mit `tasks`, `habits`, `habit_logs`, `sleep_logs`, `health_logs`, `checkins`, **`journal_entries`** und **`life_area_snapshots`** (Datum als Schlüssel, Werte als JSON, `updated_at`).
- **Check-in-Migration:** Bestehende Datenbanken bekommen die neuen Spalten `motivation`, `calmness`, `emotions` (CSV) und `gratitude` per `ALTER TABLE ADD COLUMN`; alte Check-ins bleiben erhalten und lesen sich als „nicht angegeben“.
- **Alte Einzelplatz-Datei:** Beim Registrieren des ersten Kontos wird eine vorhandene `daily-planner.db` (inkl. `-wal`/`-shm`) nach `users/user-1.db` verschoben und dem ersten Konto zugeordnet.
- **Demo-Daten** werden mit `DAILY_PLANNER_SEED_DEMO=1` beim Registrieren in jede neue, leere Konto-DB geschrieben (frei erfunden): u. a. 4 Aufgaben, 3 Boxen, 7 Schlaftage, 10 Health-Tage, 5 erweiterte Check-ins mit Gefühlen/Dankbarkeit, 4 Tagebucheinträge und 1 Lebensrad-Snapshot.

## Schnellstart (0 €, lokal, ohne Secrets im Repo)

Voraussetzung: .NET 9 SDK. Für die lokale KI zusätzlich [Ollama](https://ollama.com) mit einem Modell – Standard ist `qwen3.5:4b` (`ollama pull qwen3.5:4b`). Ohne Ollama startet der Planer normal; der KI-Tab zeigt dann einen Hinweis samt Pull-Befehl.

```bash
dotnet run --project src/DailyPlanner.Api -c Release
# App: http://localhost:5180
# KI (optional): Ollama muss lokal laufen, Standard http://localhost:11434
```

- Beim ersten Öffnen **Konto erstellen** wählen; danach startet das Onboarding. Weitere Konten über „Abmelden“ → „Jetzt registrieren“; jeder Account sieht nur seine eigenen Daten.
- Standardmäßig entstehen `runtime-data/accounts.db` und `runtime-data/users/user-<id>.db` im Repo-Root (per `.gitignore` ausgeschlossen, niemals `data/`).
- **Bindung:** Standard ist `http://localhost:5180` (nur PC). Tipp: Im Desktop-Browser (Edge/Chrome) lässt sich die App als eigenes App-Fenster installieren. Für das iPhone im Heim-WLAN siehe unten.

| Umgebungsvariable | Bedeutung |
| --- | --- |
| `DAILY_PLANNER_IMPORT_TOKEN` | Geheimer Token für alle Import-Endpunkte. Fehlt er, antworten diese mit `503` (fail-closed). |
| `DAILY_PLANNER_DB_PATH` | Pfad der alten Einzelplatz-DB bzw. der ersten Planner-Datei; `accounts.db` und `users/` liegen im selben Ordner. |
| `DAILY_PLANNER_DATA_DIR` | Eigener Datenordner (statt `runtime-data/`). |
| `DAILY_PLANNER_SEED_DEMO` | `1`/`true` füllt jede neue, leere Konto-DB mit erfundenen Demo-Daten. |
| `DAILY_PLANNER_MAX_XML_MB` | Upload-Limit für `export.xml` in MB (Standard 8, erlaubt 1–100). |
| `DAILY_PLANNER_OLLAMA_URL` | URL der Ollama-Instanz für die KI (Standard `http://localhost:11434`). |
| `DAILY_PLANNER_OLLAMA_MODEL` | Ollama-Modell für die KI (Standard `qwen3.5:4b`). |
| `ASPNETCORE_URLS` | z. B. `http://0.0.0.0:5180` für Heim-WLAN-Zugriff. |

## Tests & Prüfung

```bash
dotnet build DailyPlanner.sln -c Release
dotnet test DailyPlanner.sln -c Release
```

Gemessen am 29.12.2026 und 01.01.2027 (lokal, Windows, .NET SDK 9.0.304, Ollama 0.40.26):

- Release-Build: 0 Warnungen, 0 Fehler.
- xUnit: **77/77 Tests grün** – 68 Tests aus den vorherigen Runden sowie 9 neue Journal-Tests (`JournalTests.cs`): Validierung (Check-in inkl. Antrieb/Ruhe/Gefühlen/Dankbarkeit, Journal-Felder, Tags, Lebensrad), Journal-CRUD/Suche mit Escaping/Statistik, Lebensrad-Snapshots, Check-in-Migration einer alten DB, Demo-Seed-Erweiterung und zwei KI-Kontext-Tests (Tagebuch-/Lebensrad-/Fokus-Eintrag im Kontext).
- Live-API-Check am 01.01.2027 gegen einen frischen temporären Datenordner außerhalb des Repos (Server mit `DAILY_PLANNER_SEED_DEMO=1`, Import-Token; `curl` + Node-`fetch`): über 80 Prüfungen, alle fachlichen grün – Demo-Journal (4 Einträge, Streak, aktive Tage), Journal anlegen (`201`), Suche nach Titel, `%` und `_` (jeweils Literal-Treffer), 404/400-Fälle (leerer Text, ungültiger Tag, 9 Tags, Stimmung 6, ungültiges Datum), Bearbeiten (`200`), Löschen (`204`), Schutz ohne Cookie (`401`), Konto-Isolation (zwei Konten mit eigener DB: gleiche IDs stören sich nicht, angelegte Einträge und Lebensrad-Snapshots bleiben getrennt), Check-in mit Antrieb/Ruhe/Gefühlen/Dankbarkeit inkl. `400` bei 6 Gefühlen, unbekanntem Gefühl, fehlender Stimmung, Motivation 6 und Dankbarkeit > 500, Mental-Antwort mit Gefühlen/Journal/Trend, Lebensrad anlegen/überschreiben/Validierungsfehler, KI-Status (`available:true`, `qwen3.5:4b`), KI-Chat mit `journalEntryId` (`200`, nicht-leere Antwort), unbekannte Eintrags-ID (`404`), Logout (`200`, danach `401`). Eine Bash-Prüfung war falsch formuliert (ein Upsert am selben Datum ersetzt den Snapshot, der Verlauf bleibt 1); separat nachgeprüft: ein zweiter Tag ergänzt den Verlauf auf 2 Einträge, „latest“ bleibt der jüngste Tag. UTF-8-Einträge mit Umlauten, Umlaut-Tags und Umlaut-Suche wurden per Node-`fetch` geprüft (7/7). Temp-Daten und Skripte danach gelöscht.
- Browser-Check (Chromium-Preview) am 01.01.2027: **Desktop 1440 × 900** – Registrierung → 4-Schritte-Onboarding mit Live-Farbvorschau → Dashboard (Hero, 4 Ringe, Liniendiagramm, Journal-Heatmap, Balken, KI-Status) → Schnellnotiz speichert Eintrag → Journal (Impuls, Titel/Text/Stimmung/Tags, Speichern, Suche, „Mit KI besprechen“ mit Bezug-Chip und automatischer Antwort, Folge-Frage, „Neu“, Tages-Briefing) → Mental (Kennzahlen, 3 Reihen, Gefühlsbalken, Trend, Journal-Stats, Atem-Pause mit Phasenwechsel und Rundenzähler, Lebensrad-Slider mit Live-Vorschau und Speichern Ø 7,2) → Tag (Check-in: Pflichtwerte, optionale Werte ab-/anwählbar, 5-Gefühle-Limit mit Hinweis, Speichern) → Woche → Profil (Akzent/Design/Bereiche, Hell + Teal und zurück zu Dunkel + Violett, „Schlaf“ aus- und wieder eingeblendet, nach Neuladen erhalten) → Import-Ansicht. **Mobil 440 × 900:** Sidebar wird Kopfzeile, 7 Tabs passen in die feste untere Leiste, Karten einspaltig, kein horizontaler Überlauf. Konsole sauber (keine Fehler nach dem Anmelden). Ein anfänglich falsches Mobillayout (Navigationsleiste oben statt unten durch `backdrop-filter` und zu breite Buttons) wurde behoben und danach erneut geprüft.
- `node --check` für `app.js` und `sw.js`: OK. Im Frontend keine externen URLs/CDNs (außer SVG-Namespace und Doku-Beispielen), keine `innerHTML`/`eval`-Aufrufe; Service Worker `daily-planner-v4` überspringt alle `/api/`-Pfade und hält die App-Shell vor. Frühere Live-Checks (29.12.2026) deckten CRUD, XML inkl. DTD/413 und Importe ab; sie wurden heute nicht alle wiederholt.
- **Nicht geprüft (offen):** echtes iPhone/Android-PWA-Installation, echter iOS-Kurzbefehl, echter Apple-Health-Export; Darstellung unter 440 px Breite; andere Browser als Chromium; Betrieb hinter HTTPS/Reverse-Proxy; Sitzungsablauf nach 30 Tagen; Last-/Angriffstests; Offline-Betrieb der PWA in dieser Runde; Installation als Desktop-App-Fenster; KI mit anderen Modellen als `qwen3.5:4b`; 503/504-Fälle der KI und Krisenverhalten des Modells (nicht klinisch geprüft); Barrierefreiheits-Audit.

## REST-API (Auszug)

| Methode & Pfad | Zweck |
| --- | --- |
| `POST /api/auth/register` | Konto anlegen: `{ "username": "...", "password": "..." }` → `201` mit `{ user, profile }`, setzt Cookie `dp_session` (HttpOnly, SameSite=Lax, 30 Tage). Doppelter Name `409`, ungültige Eingaben `400`. |
| `POST /api/auth/login` | Anmelden, gleiche Antwort wie Registrierung; falsche Daten `401`. |
| `POST /api/auth/logout` | Sitzung beenden, Cookie löschen (`200`). |
| `GET /api/auth/me` | Aktuelles Konto + Profil; ohne gültige Sitzung `401`. |
| `PUT /api/auth/profile` | Profil speichern: `{ displayName, goal, focusAreas, accent, theme, completeOnboarding }`. Erlaubte Bereiche: `tasks,habits,sleep,health,checkin,ai` (mindestens einer); `accent`: `teal,violet,coral,ocean,amber`; `theme`: `auto,light,dark`. |
| `GET /api/day/{date}` | Tag: Aufgaben, Boxen, Schlaf, Health, Check-in (nur eigenes Konto) |
| `GET /api/week/{date}` | Woche (Mo–So) um das Datum: Matrix, Streaks, Durchschnitte, Summen, offene Aufgaben |
| `POST /api/tasks` · `PATCH /api/tasks/{id}` · `DELETE /api/tasks/{id}` | Aufgaben anlegen, abhaken, löschen |
| `POST /api/habits` · `DELETE /api/habits/{id}` · `PUT /api/habits/{id}/log` | Boxen anlegen, löschen, Häkchen pro Datum setzen |
| `PUT /api/checkins/{date}` | Check-in speichern: `{ mood, energy, stress, reflection, motivation?, calmness?, emotions?, gratitude? }`; mood/energy/stress 1–5 (Pflicht), motivation/calmness optional 1–5, emotions höchstens 5 aus dem festen Katalog, Dankbarkeit max. 500, Reflexion max. 2.000 Zeichen. |
| `GET /api/mental?days=30` | Check-ins, Emotion-Auswertung, Schlaf/Stimmung-Vergleich und Journal-Statistik (1–365 Tage) |
| `GET /api/journal?days=90&q=` | Tagebucheinträge im Zeitraum (1–3650 Tage, Standard 90) mit optionaler Suche (max. 100 Zeichen) und Statistik (`entries`, `stats`) |
| `GET /api/journal/{id}` · `POST /api/journal` · `PUT /api/journal/{id}` · `DELETE /api/journal/{id}` | Eintrag lesen, anlegen (`201`), bearbeiten (`200`), löschen (`204`). Body: `{ date, title?, body, mood?, tags?, prompt? }`; Validierungsfehler `400`, unbekannt `404`. |
| `GET /api/life-areas` | Lebensrad: `{ latest, history }` (letzte 6 Snapshots, jüngster zuerst) |
| `PUT /api/life-areas/{date}` | Lebensrad speichern: `{ scores: { arbeit, beziehungen, gesundheit, wachstum, freizeit, sinn } }`, alle sechs Pflicht, Werte 1–10, unbekannte Schlüssel `400`; Antwort Snapshot mit `average`. |
| `PUT /api/health/{date}` | Manuelle Health-Werte setzen (`steps`, `waterMl`, `activeMinutes`, `restingHr`, `weightKg`; nur übergebene Felder) |
| `POST /api/sleep/manual` | Schlaf manuell (`date`, `durationMinutes`, optionale Phasen), Quelle `manual` |
| `POST /api/sleep/import` 🔒 | Schlaf-JSON (+ optional `steps`, `waterMl`, `activeMinutes`, `restingHr`, `weightKg`) |
| `POST /api/health/import` 🔒 | Health-JSON (`date` + mindestens ein Wert) |
| `POST /api/sleep/import-xml` 🔒 | `export.xml` hochladen (max. 8 MB, kein DTD/XXE) |
| `GET /api/export` | Alle Daten des angemeldeten Kontos als JSON-Download (Version 1.1 inkl. `journalEntries`, `lifeAreas`) |
| `GET /api/ai/status` | Prüft, ob Ollama erreichbar ist und das Modell vorliegt (`available`, `model`, `message`). |
| `POST /api/ai/chat` | Lokale KI-Antwort: `{ date, messages: [{ role, content }], journalEntryId? }` (Rollen `user`/`assistant`, max. 20 Nachrichten, je max. 2000 Zeichen, gesamt 12000, letzte Nachricht von `user`). Mit `journalEntryId` wird der Eintrag als Fokus in den Kontext geladen (`404`, wenn unbekannt). Antwort `{ answer, model, date }`; `503`, wenn Ollama/Modell fehlt; `504` bei Zeitüberschreitung (150 s). |

- **🔒 Import-Endpunkte:** brauchen `DAILY_PLANNER_IMPORT_TOKEN` als Header `X-Import-Token` oder `Authorization: Bearer`. Ohne gesetzten Token `503`, fehlend/falsch `401`. Sie brauchen **kein** Login-Cookie: Ziel ist standardmäßig das erste Konto, mit Header `X-Planner-User: <benutzername>` ein anderes Konto (`404`, wenn unbekannt). Gibt es noch kein Konto: `409`.
- **Alle anderen `/api/*`-Endpunkte** (Tag, Woche, Aufgaben, Boxen, Check-ins, Mental, Journal, Lebensrad, Health, Schlaf manuell, Export, KI) verlangen eine gültige Anmeldung und liefern sonst `401`. Jedes Konto sieht und ändert nur seine eigene Planner-Datei.

### Beispiel-`curl` für den iOS-Kurzbefehl (Schlaf + Health)

```bash
TOKEN="DEIN_TOKEN"
curl -X POST http://localhost:5180/api/sleep/import \
  -H "Content-Type: application/json" \
  -H "X-Import-Token: $TOKEN" \
  -d '{"date":"2026-12-29","durationMinutes":455,"awakeMinutes":20,"coreMinutes":240,"remMinutes":95,"deepMinutes":100,"steps":8120,"activeMinutes":42,"restingHr":58,"weightKg":74.5}'
```

Nur Health (ohne Schlaf):

```bash
curl -X POST http://localhost:5180/api/health/import \
  -H "Content-Type: application/json" \
  -H "X-Import-Token: $TOKEN" \
  -d '{"date":"2026-12-29","steps":8120,"waterMl":1500,"activeMinutes":42,"restingHr":58,"weightKg":74.5}'
```

`export.xml` hochladen:

```bash
curl -X POST http://localhost:5180/api/sleep/import-xml \
  -H "Content-Type: application/xml" \
  -H "X-Import-Token: $TOKEN" \
  --data-binary @export.xml
```

Mehrere Konten: Mit `-H "X-Planner-User: ben"` (Benutzername) an ein bestimmtes Konto importieren; ohne Header gilt das erste Konto.

KI mit Tagebuchbezug (nur mit Anmeldung; Ollama muss laufen):

```bash
curl -X POST http://localhost:5180/api/ai/chat \
  -H "Content-Type: application/json" \
  -b cookies.txt \
  -d '{"date":"2026-12-29","journalEntryId":5,"messages":[{"role":"user","content":"Was fällt dir in meinem Tagebucheintrag auf?"}]}'
```

(`cookies.txt` entsteht z. B. mit `curl -c cookies.txt -H "Content-Type: application/json" -d '{"username":"...","password":"..."}' http://localhost:5180/api/auth/login`.)

Pflicht beim Schlaf-JSON sind `date` (`YYYY-MM-DD`) und `durationMinutes` (1–1440); `source` ist optional (Standard `apple-watch`). Beim Health-JSON sind `date` und mindestens einer der Werte `steps` (0–200000), `waterMl` (0–10000), `activeMinutes` (0–1440), `restingHr` (20–250), `weightKg` (20–400) nötig.

## Lokale Life-Planner-KI (Ollama)

- Der Tab **KI-Coach** bietet Tages-Briefing, Tages-Reflexion, Wochen-Review, Tagebuch-Coaching und freien Chat zum gewählten Tag. Der Server baut den Kontext aus Aufgaben, Tages-Boxen, Schlaf, Health, Check-in (inkl. Antrieb, Ruhe, Gefühlen, Dankbarkeit), Wochenwerten, 30-Tage-Vergleich, Tagebuch-Auszügen, Journal-Statistik, Lebensrad und optional einem fokussierten Tagebucheintrag.
- Die Systemvorgabe beschreibt die Rolle als „KI-Coach und Tagebuch-Begleiter“: einfühlsam, ohne Diagnosen oder Therapieansprüche, bei Krisenhinweisen mit Verweis auf Notruf 112 oder lokale Krisenhilfe. Das Modell kann sich trotzdem irren; Antworten sind Denkanstöße, keine medizinische oder psychologische Beratung.
- Antworten kommen ausschließlich von der lokalen Ollama-Instanz (Standard `http://localhost:11434`, Modell `qwen3.5:4b`). Keine Cloud, keine API-Schlüssel; der Gesprächsverlauf bleibt im Speicher der geöffneten Seite und wird nicht in der Datenbank gespeichert.
- Modell wechseln: `ollama pull <modell>` und `DAILY_PLANNER_OLLAMA_MODEL=<modell>` setzen. Mit `DAILY_PLANNER_OLLAMA_URL` lässt sich eine andere Ollama-Adresse setzen – dorthin gehen dann die Planerdaten (inkl. Tagebuchauszügen und Lebensrad).
- Grenzen: Kleine lokale Modelle können sich irren oder Details verwechseln. Aufgaben, Status und Zahlen bitte in den Tages- und Wochenansichten gegenprüfen. In akuten Krisen nicht auf die KI verlassen, sondern Notruf 112 oder lokale Krisenhilfe kontaktieren.

## Apple-Watch-Schlafimport per iOS-Kurzbefehl

1. **PC und iPhone im selben WLAN** verbinden. API auf dem PC für das Heim-WLAN starten:

   ```bash
   # Git Bash
   DAILY_PLANNER_IMPORT_TOKEN="DEIN_LANGES_TOKEN" ASPNETCORE_URLS="http://0.0.0.0:5180" \
     dotnet run --project src/DailyPlanner.Api -c Release
   ```

   > **Warnung:** `0.0.0.0` öffnet die App für alle Geräte im lokalen Netz, ohne HTTPS. Nur in einem vertrauenswürdigen Heim-WLAN nutzen, ein langes Token setzen und Windows-Firewall nur für private Netze erlauben. Danach wieder auf `localhost` zurückstellen. Anmeldung und Sitzungscookie laufen über HTTP unverschlüsselt – für sensible Daten nur das eigene Heimnetz nutzen.
2. In der **Kurzbefehle-App** einen neuen Kurzbefehl anlegen.
3. Aktion **„Health-Samples suchen“** (Find Health Samples): Typ Schlafanalyse, Zeitraum letzte Nacht, Werte der Schlafphasen bzw. „Asleep“. Die Dauer je Sample (Ende minus Start) in Minuten summieren.
4. Mit der Aktion **„Text“** ein JSON wie das Beispiel bauen (`date` = heutiges Datum, `durationMinutes` = Summe). Optional `steps`, `activeMinutes`, `restingHr`, `weightKg` aus Health-Samples derselben Aktion ergänzen.
5. Aktion **„Inhalte von URL abrufen“**: `POST` auf `http://<PC-IP>:5180/api/sleep/import`, Header `Content-Type: application/json` und `X-Import-Token: DEIN_TOKEN`, Anfrageinhalt = JSON-Text. Optional Header `X-Planner-User: <benutzername>` ergänzen, sonst landet der Import beim ersten Konto.
6. Kurzbefehl testen und optional per Automation (z. B. „Beim Schlaf-Wecken“ oder täglich morgens) starten. Die genauen Aktionsnamen können je nach iOS-Version leicht abweichen; die App zeigt dieselbe Anleitung unter **Import**.

Der Import ist idempotent: pro Datum + Quelle wird aktualisiert (Upsert), ein doppelter Lauf erzeugt keine Duplikate.

## `export.xml` aus Apple Health

- In der Health-App → Profil → „Daten exportieren“; die Datei heißt `export.xml` und ist oft **sehr groß** (häufig weit über 8 MB). Das Standard-Upload-Limit beträgt 8 MB (`DAILY_PLANNER_MAX_XML_MB` erhöht es bis 100 MB); zu große Dateien werden mit `413` abgelehnt.
- Gelesen werden **nur**:
  - `HKCategoryTypeIdentifierSleepAnalysis`: Schlafphasen werden pro Nacht (Datum des Endes) summiert (`Asleep`, `Core`, `REM`, `Deep`; `Awake` separat; `InBed` ignoriert).
  - `HKQuantityTypeIdentifierStepCount`: Schritte werden pro Tag (Startdatum) summiert.
  - `HKQuantityTypeIdentifierRestingHeartRate`: Ruhepuls wird pro Tag gemittelt.
  - Alle anderen Records werden ignoriert. Quelle in der DB: `apple-health-xml` (Schlaf: `apple-watch`).
- **Sicherheit:** DTD und externe Entities sind verboten (`DtdProcessing.Prohibit`, `XmlResolver = null`); fehlerhaftes XML oder DTD liefern `400`.
- **Grenzen:** Apple-Health-Exporte enthalten teils Samples mehrerer Geräte; die Schritte-Summe kann deshalb über dem in der Health-App angezeigten Tageswert liegen. Records mit unbekannten Werten oder ohne Dauer werden als „übersprungen“ gezählt.

## iPhone-PWA („Zum Home-Bildschirm“)

Die App ist desktop-first, lässt sich aber weiterhin auf dem iPhone öffnen und installieren.

1. App auf dem iPhone in **Safari** öffnen (`http://<PC-IP>:5180` im Heim-WLAN oder `http://localhost:5180` auf dem PC) und mit dem eigenen Konto anmelden.
2. Teilen-Symbol → **„Zum Home-Bildschirm“** → Name bestätigen. Dank `manifest.webmanifest`, `apple-mobile-web-app-capable` und Apple-Touch-Icon startet sie im Standalone-Modus.
3. **Hinweis Offline:** Der Service Worker cacht nur die statische App-Shell. Er ist nur in sicheren Kontexten aktiv (auf dem PC via `http://localhost` oder generell mit HTTPS); über `http://<PC-IP>` zeigt das iPhone die App, lädt die Shell aber ohne Service-Worker-Cache. Die Daten selbst kommen immer von der lokalen API auf dem PC – ohne PC/Server sind sie nicht erreichbar.

## Datenschutz & Sicherheit

- Alle Konten, Profile, Tagebucheinträge, Mental-Daten und Lebensrad-Snapshots liegen ausschließlich lokal in `accounts.db` und `users/user-<id>.db` (bzw. im per `DAILY_PLANNER_DATA_DIR`/`DAILY_PLANNER_DB_PATH` gesetzten Ordner) – keine Cloud, keine Telemetrie, keine externen Schriften/CDNs.
- Passwörter werden nur als PBKDF2-HMAC-SHA256-Hash mit zufälligem Salz gespeichert, nie im Klartext. Sitzungstokens sind zufällig (32 Byte), stehen nur im HttpOnly-/SameSite=Lax-Cookie und werden in der DB nur als SHA-256-Hash abgelegt; Abmelden löscht die Sitzung. Bei HTTPS (`Secure`) wird das Cookie nur über HTTPS gesendet.
- **Grenzen:** Kein E-Mail-Versand, keine Passwort-Zurücksetzung (Passwort vergessen = Konto lokal nicht mehr zugänglich), kein Rate-Limit/Brute-Force-Schutz, keine Zwei-Faktor-Anmeldung. Wer Zugriff auf den PC oder Datenordner hat, kann die SQLite-Dateien lesen. Über `http://` im LAN (z. B. `0.0.0.0`) gehen Login-Daten unverschlüsselt durchs Netz – nur im eigenen Heim-WLAN nutzen.
- Die lokale KI sendet den Planerkontext des gewählten Tages inklusive Tagebuchauszügen, Emotionsauswertung, Lebensrad und – falls gewählt – des fokussierten Tagebucheintrags an die konfigurierte Ollama-Instanz (Standard `http://localhost:11434`). Nur wenn `DAILY_PLANNER_OLLAMA_URL` auf eine andere Adresse gesetzt wird, gehen diese Daten dorthin.
- Demo-Daten sind **frei erfunden** und werden nur mit `DAILY_PLANNER_SEED_DEMO=1` in eine leere Konto-DB geschrieben.
- Repository enthält keine Datenbank, keine echten Gesundheits- oder Tagebuchdaten, keine Tokens und keine `.env`-Datei.
- Kein Medizinprodukt: Werte, Gefühle, Lebensrad und KI-Antworten dienen nur der persönlichen Übersicht und Reflexion. In Krisen gilt: Notruf 112 oder lokale Krisenhilfe.

`[PLATZHALTER: Demo-GIF]`
