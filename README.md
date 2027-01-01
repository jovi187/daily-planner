# daily-planner

**Lokaler Daily Planner als mobile-first PWA mit eigenen Konten, Kennenlern-Onboarding, persönlichem Start-Dashboard, Tages-Aufgaben, abhakbaren Tages-Boxen, Tag- und Wochenansicht, Mental-Health-Check-in, Apple-Watch-Schlafimport mit Health-Tracker (Schritte, Wasser, Bewegung, optional Ruhepuls und Gewicht) sowie lokalem Life-Planner-KI über Ollama.**

> **KI-Hinweis:** Bauart `KI-Agent-Workflow`. Idee, Aufgabenstellung, Prompt-Steuerung und Prüfung: Jonas Jovanovic. Code, Tests und Dokumentation: KI-generiert mit Freebuff und geprüft.

Persönliches Tracking- und Wohlfühl-Tagebuch – **kein Medizinprodukt**, keine Diagnose und kein Ersatz für ärztlichen Rat.

`[PLATZHALTER: Demo-GIF]`

## Architektur in 5 Zeilen

- `src/DailyPlanner.Core`: Modelle, Validierung, Apple-Health-XML-Parser (`AppleHealthXmlParser`), Auswertung (`PlannerStats`), KI-Coach (`AiCoach`) und SQLite-Speicher (`PlannerStore`, `Microsoft.Data.Sqlite`). In `Accounts.cs` liegen lokale Konten, Sitzungen und Profile (`AuthStore`) sowie die Zuordnung je Konto zu einer eigenen Planner-Datei (`UserStoreProvider`, inkl. Übernahme einer alten `daily-planner.db`).
- `src/DailyPlanner.Api`: .NET 9 Minimal API mit Konten-Endpunkten (Session-Cookie), geschützten Daten-Endpunkten, Import-Token-Schutz und Ausliefern der PWA aus `wwwroot/`.
- `wwwroot/`: reines HTML/CSS/JS ohne Build-Tool, ohne externe CDNs und ohne `innerHTML` mit Nutzereingaben; Manifest, Icons und Service Worker cachen nur die statische App-Shell, nie `/api/`-Antworten.
- `tests/DailyPlanner.Core.Tests`: xUnit-Tests (Validierung, Token-Schutz, Upserts, XML-Aggregation mit Inline-XML, Wochen-Streaks/Durchschnitte, Demo-Seed, Konten/Sitzungen/Profile, Konto-Isolation und Legacy-Übernahme).
- Lokal, kostenlos, ohne Cloud und ohne API-Schlüssel; Laufzeitdaten liegen nur im Datenordner (Standard `runtime-data/`, per `.gitignore` ausgeschlossen).

## Was die App kann

- **Konto & Anmeldung:** Registrieren und Anmelden mit Benutzername (3–32 Zeichen: Buchstaben, Ziffern, `.`, `_`, `-`) und Passwort (8–200 Zeichen). Konten, Sitzungen und Profile liegen in `accounts.db`; jede Person hat ihre eigene Planner-Datei `users/user-<id>.db`. Es gibt kein E-Mail-Konto und keine Passwort-Zurücksetzung.
- **Kennenlernen (Onboarding):** Nach der ersten Registrierung führt ein 4-Schritte-Assistent durch Name, Ziel, gewünschte Bereiche und Look (Akzentfarbe + Hell/Dunkel). Das Profil wird gespeichert und beim nächsten Login übersprungen.
- **Start-Dashboard mit Grafiken:** Begrüßungskarte mit Datum, Name, Ziel und Fokus-Chips; Fortschrittsringe für Aufgaben und Tages-Boxen; SVG-Balkendiagramme für Aufgaben, Schlaf, Schritte und Wasser; SVG-Liniendiagramm für Stimmung und Energie (14 Tage); Ringe je Tages-Box mit Streak; Schnellstart für das KI-Briefing.
- **Personalisierung:** Bereiche (`Aufgaben`, `Tages-Boxen`, `Schlaf`, `Health`, `Check-in`, `KI-Coach`) lassen sich im Profil ein- und ausblenden und verschwinden dann aus Start, Tag, Woche sowie passenden Tabs. Akzentfarben: Teal, Violett, Koralle, Ozean, Sonne. Designs: Automatisch (folgt dem System), Hell, Dunkel. Alles wird pro Konto gespeichert.
- **Tag:** Aufgaben hinzufügen, abhaken, löschen; Tages-Boxen (Habits) abhaken; Schlaf-Karte des Tages (Dauer, Phasen, Quelle); kompakte **Health-Karte** mit Schritten, Wasser inkl. `+250 ml`-Button, Bewegungsminuten, optional Ruhepuls und Gewicht; Check-in mit Stimmung, Energie, Stress (je 1–5) und Notiz.
- **Woche:** Kennzahlen-Kacheln passend zu den aktiven Bereichen, Mo–So-Matrix der Boxen mit Streak und Wochenzähler, SVG-Balkendiagramme für Schlaf, Schritte und Wasser, offene Aufgaben der Woche.
- **Mental Health:** Check-in-Verlauf (30 Tage) und Vergleich Schlafdauer vs. Stimmung/Energie (Nächte unter bzw. ab dem eigenen Schlaf-Schnitt) – klar als persönliches Wohlfühl-Tagebuch gekennzeichnet.
- **KI (lokal, optional):** Tab „KI“ mit Tages-Briefing, Wochen-Rückblick und freiem Chat (nur mit Anmeldung). Der Server baut den Kontext aus Aufgaben, Tages-Boxen, Schlaf, Health, Check-in, Wochenwerten und 30-Tage-Vergleich des gewählten Tages. Der Verlauf bleibt nur im Speicher der geöffneten Seite (die Oberfläche sendet höchstens 12 Nachrichten).
- **Import/Setup:** Beispiel-JSON, Kurzanleitung iOS-Kurzbefehl, Upload für `export.xml` (mit Größenwarnung), manuelle Schlaf-Eingabe, JSON-Export der Daten des angemeldeten Kontos.
- **Health-Zusammenführung pro Tag:** Quellen werden feldweise gemischt (Priorität `manual` > `apple-watch` > `apple-health-xml`). So ergänzen sich z. B. Wasser aus manueller Eingabe und Schritte vom Kurzbefehl. Beim Schlaf wird pro Tag der zuletzt aktualisierte Eintrag angezeigt.

## Speicherung der Konten und Daten

- `accounts.db` (im Datenordner): Tabellen `users` (Benutzername kleingeschrieben eindeutig, PBKDF2-HMAC-SHA256 mit 210.000 Iterationen, 16-Byte-Salz, 32-Byte-Hash), `sessions` (nur SHA-256-Hash des Sitzungstokens, 30 Tage gültig) und `profiles` (Anzeigename, Ziel, Bereiche, Akzent, Design, `onboarding_done`).
- `users/user-<id>.db`: je Konto eine eigene Planner-Datenbank mit dem unveränderten Datenmodell (`tasks`, `habits`, `habit_logs`, `sleep_logs`, `health_logs`, `checkins`).
- **Alte Einzelplatz-Datei:** Beim Registrieren des ersten Kontos wird eine vorhandene `daily-planner.db` (inkl. `-wal`/`-shm`) nach `users/user-1.db` verschoben und dem ersten Konto zugeordnet.
- **Demo-Daten** werden mit `DAILY_PLANNER_SEED_DEMO=1` beim Registrieren in jede neue, leere Konto-Datenbank geschrieben (frei erfunden).

## Schnellstart (0 €, lokal, ohne Secrets im Repo)

Voraussetzung: .NET 9 SDK. Für die lokale KI zusätzlich [Ollama](https://ollama.com) mit einem Modell – Standard ist `qwen3.5:4b` (`ollama pull qwen3.5:4b`). Ohne Ollama startet der Planer normal; der KI-Tab zeigt dann einen Hinweis samt Pull-Befehl.

```bash
dotnet run --project src/DailyPlanner.Api -c Release
# App: http://localhost:5180
# KI (optional): Ollama muss lokal laufen, Standard http://localhost:11434
```

- Beim ersten Öffnen **Konto erstellen** wählen; danach startet das Onboarding. Weitere Konten lassen sich über „Abmelden“ → „Jetzt registrieren“ anlegen; jeder Account sieht nur seine eigenen Daten.
- Standardmäßig entstehen `runtime-data/accounts.db` und `runtime-data/users/user-<id>.db` im Repo-Root (per `.gitignore` ausgeschlossen, niemals `data/`).
- **Bindung:** Standard ist `http://localhost:5180` (nur PC). Für das iPhone im Heim-WLAN siehe unten.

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
- xUnit: **68/68 Tests grün** – 45 Tests für Schlaf/Health, Token-Schutz, XML, Wochen-/Mental-Auswertung und Demo-Seed, 14 KI-Tests (Kontextaufbau, Validierung, Ollama-Client, Status, Einstellungen) sowie 9 Konto-Tests (Registrierung/Login, doppelter Name, Passwort-Hashing, Sitzungen/Logout, Profil-Validierung, Konto-Isolation, Demo-Seed pro Konto, Legacy-Übernahme).
- Live-API-Check per `curl` am 01.01.2027 gegen temporären Datenordner außerhalb des Repos (Server mit `DAILY_PLANNER_SEED_DEMO=1` und gesetztem Import-Token): **37 Prüfungen grün** – Registrierung (`201`, `onboardingDone:false`), `/api/auth/me`, Daten-/KI-/Export-Endpunkte ohne Cookie `401`, Profil speichern, Validierungsfehler (`400`/`409` bei doppeltem Namen inkl. Groß-/Kleinschreibung), zwei Konten mit getrennten Aufgaben, falsches Passwort `401`, Login `200`, Logout beendet die Sitzung (`401`), Import ohne/falschem Token `401`, Import mit Token landet standardmäßig beim ersten Konto, `X-Planner-User: ben` beim zweiten Konto, unbekannter Nutzer `404`, `health/import` `200`, `ai/status` `available:true` mit `qwen3.5:4b`, Export `200`, Profil bleibt erhalten. Der `503`-Fall (kein Token konfiguriert) ist durch Unit-Tests abgedeckt und wurde heute nicht erneut live geprüft. Temp-Daten danach gelöscht.
- Browser-Check (Chromium-Preview, 440 × 1302 px) am 01.01.2027: Registrierung → 4-Schritte-Onboarding (Name, Ziel, Bereiche abwählen, Akzent „Koralle“ + Dunkel mit sofortiger Vorschau) → Start-Dashboard mit Begrüßung, Ringen, Balken- und Liniendiagramm; Heute-Karte, Schlaf- und Aufgaben-Abschnitte in Tag und Woche nur für aktive Bereiche; Profiländerung auf „Ozean“ + Hell, Health ergänzt, KI entfernt → Karten/Tab ausgeblendet, nach Neuladen weiterhin angemeldet und Einstellungen erhalten; Abmelden, falsches Passwort mit Fehlermeldung, Login führt ohne erneutes Onboarding zum Dashboard; KI-Button „Tages-Briefing starten“ löst `POST /api/ai/chat` (`200`) aus und zeigt die Antwort. Keine unerwarteten Konsolenfehler (nur der erwartete `401` beim absichtlich falschen Login). Kein Test auf echtem iPhone oder in anderen Browsern.
- `node --check` für `app.js` und `sw.js`: OK. Im Frontend keine externen URLs/CDNs (außer dem SVG-Namespace), keine `innerHTML`/`eval`-Aufrufe; der Service Worker (`daily-planner-v3`) überspringt weiterhin alle `/api/`-Pfade. Frühere Live-Checks (29.12.2026, 74/74) deckten CRUD, XML inkl. DTD/413 und Importe ab; sie wurden heute nicht alle wiederholt.
- **Nicht geprüft (offen):** echte iPhone-PWA-Installation, echter iOS-Kurzbefehl, echter Apple-Health-Export; Darstellung auf kleinen Smartphone-Breiten; andere Browser als Chromium; Betrieb hinter HTTPS/Reverse-Proxy; Sitzungsablauf nach 30 Tagen; Last-/Angriffstests; KI mit anderen Modellen als `qwen3.5:4b` und `llama3.2:latest`.

## REST-API (Auszug)

| Methode & Pfad | Zweck |
| --- | --- |
| `POST /api/auth/register` | Konto anlegen: `{ "username": "...", "password": "..." }` → `201` mit `{ user, profile }`, setzt Cookie `dp_session` (HttpOnly, SameSite=Lax, 30 Tage). Doppelter Name `409`, ungültige Eingaben `400`. |
| `POST /api/auth/login` | Anmelden, gleiche Antwort wie Registrierung; falsche Daten `401`. |
| `POST /api/auth/logout` | Sitzung beenden, Cookie löschen. |
| `GET /api/auth/me` | Aktuelles Konto + Profil; ohne gültige Sitzung `401`. |
| `PUT /api/auth/profile` | Profil speichern: `{ displayName, goal, focusAreas, accent, theme, completeOnboarding }`. Erlaubte Bereiche: `tasks,habits,sleep,health,checkin,ai` (mindestens einer); `accent`: `teal,violet,coral,ocean,amber`; `theme`: `auto,light,dark`. |
| `GET /api/day/{date}` | Tag: Aufgaben, Boxen, Schlaf, Health, Check-in (nur eigenes Konto) |
| `GET /api/week/{date}` | Woche (Mo–So) um das Datum: Matrix, Streaks, Durchschnitte, Summen, offene Aufgaben |
| `POST /api/tasks` · `PATCH /api/tasks/{id}` · `DELETE /api/tasks/{id}` | Aufgaben anlegen, abhaken, löschen |
| `POST /api/habits` · `DELETE /api/habits/{id}` · `PUT /api/habits/{id}/log` | Boxen anlegen, löschen, Häkchen pro Datum setzen |
| `PUT /api/checkins/{date}` | Check-in (1–5 + Reflexion) speichern |
| `GET /api/mental?days=30` | Check-in-Verlauf + Schlaf/Stimmung-Vergleich |
| `PUT /api/health/{date}` | Manuelle Health-Werte setzen (`steps`, `waterMl`, `activeMinutes`, `restingHr`, `weightKg`; nur übergebene Felder) |
| `POST /api/sleep/manual` | Schlaf manuell (`date`, `durationMinutes`, optionale Phasen), Quelle `manual` |
| `POST /api/sleep/import` 🔒 | Schlaf-JSON (+ optional `steps`, `waterMl`, `activeMinutes`, `restingHr`, `weightKg`) |
| `POST /api/health/import` 🔒 | Health-JSON (`date` + mindestens ein Wert) |
| `POST /api/sleep/import-xml` 🔒 | `export.xml` hochladen (max. 8 MB, kein DTD/XXE) |
| `GET /api/export` | Alle Daten des angemeldeten Kontos als JSON-Download |
| `GET /api/ai/status` | Prüft, ob Ollama erreichbar ist und das Modell vorliegt (`available`, `model`, `message`). |
| `POST /api/ai/chat` | Lokale KI-Antwort: Body `{ "date": "YYYY-MM-DD", "messages": [{ "role": "user", "content": "..." }] }` (Rollen `user`/`assistant`, max. 20 Nachrichten, je max. 2000 Zeichen, gesamt 12000, letzte Nachricht von `user`); Antwort `{ answer, model, date }`. `503`, wenn Ollama oder Modell fehlt; `504` bei Zeitüberschreitung (150 s). |

- **🔒 Import-Endpunkte:** brauchen `DAILY_PLANNER_IMPORT_TOKEN` als Header `X-Import-Token` oder `Authorization: Bearer`. Ohne gesetzten Token `503`, fehlend/falsch `401`. Sie brauchen **kein** Login-Cookie: Ziel ist standardmäßig das erste Konto, mit Header `X-Planner-User: <benutzername>` ein anderes Konto (`404`, wenn unbekannt). Gibt es noch kein Konto: `409`.
- **Alle anderen `/api/*`-Endpunkte** (Tag, Woche, Aufgaben, Boxen, Check-ins, Mental, Health, Schlaf manuell, Export, KI) verlangen eine gültige Anmeldung und liefern sonst `401`. Jedes Konto sieht und ändert nur seine eigene Planner-Datei.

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

KI (nur mit Anmeldung; Ollama muss laufen):

```bash
curl -X POST http://localhost:5180/api/ai/chat \
  -H "Content-Type: application/json" \
  -b cookies.txt \
  -d '{"date":"2026-12-29","messages":[{"role":"user","content":"Kurzes Tages-Briefing, bitte."}]}'
```

(`cookies.txt` entsteht z. B. mit `curl -c cookies.txt -H "Content-Type: application/json" -d '{"username":"...","password":"..."}' http://localhost:5180/api/auth/login`.)

Pflicht beim Schlaf-JSON sind `date` (`YYYY-MM-DD`) und `durationMinutes` (1–1440); `source` ist optional (Standard `apple-watch`). Beim Health-JSON sind `date` und mindestens einer der Werte `steps` (0–200000), `waterMl` (0–10000), `activeMinutes` (0–1440), `restingHr` (20–250), `weightKg` (20–400) nötig.

## Lokale Life-Planner-KI (Ollama)

- Der Tab **KI** bietet Tages-Briefing, Wochen-Rückblick und freien Chat zum gewählten Tag. Der Server baut den Kontext aus Aufgaben, Tages-Boxen, Schlaf, Health, Check-in, Wochenwerten und dem 30-Tage-Vergleich aus Schlaf und Stimmung.
- Antworten kommen ausschließlich von der lokalen Ollama-Instanz (Standard `http://localhost:11434`, Modell `qwen3.5:4b`). Keine Cloud, keine API-Schlüssel; der Gesprächsverlauf bleibt im Speicher der geöffneten Seite und wird nicht in der Datenbank gespeichert.
- Modell wechseln: `ollama pull <modell>` und `DAILY_PLANNER_OLLAMA_MODEL=<modell>` setzen. Mit `DAILY_PLANNER_OLLAMA_URL` lässt sich eine andere Ollama-Adresse setzen – dorthin gehen dann die Planerdaten.
- Grenzen: Kleine lokale Modelle können sich irren. Die KI ist ein Denkanstoß, kein Medizinprodukt und kein Ersatz für ärztlichen Rat; sie kann trotz Prompt gelegentlich Details verwechseln. Aufgaben, Status und Zahlen bitte in den Tages- und Wochenansichten gegenprüfen.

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

1. App auf dem iPhone in **Safari** öffnen (`http://<PC-IP>:5180` im Heim-WLAN oder `http://localhost:5180` auf dem PC) und mit dem eigenen Konto anmelden.
2. Teilen-Symbol → **„Zum Home-Bildschirm“** → Name bestätigen. Dank `manifest.webmanifest`, `apple-mobile-web-app-capable` und Apple-Touch-Icon startet sie im Standalone-Modus.
3. **Hinweis Offline:** Der Service Worker cacht nur die statische App-Shell. Er ist nur in sicheren Kontexten aktiv (auf dem PC via `http://localhost` oder generell mit HTTPS); über `http://<PC-IP>` zeigt das iPhone die App, lädt die Shell aber ohne Service-Worker-Cache. Die Daten selbst kommen immer von der lokalen API auf dem PC – ohne PC/Server sind sie nicht erreichbar.

## Datenschutz & Sicherheit

- Alle Konten, Profile und Planner-Daten liegen ausschließlich lokal in `accounts.db` und `users/user-<id>.db` (bzw. im per `DAILY_PLANNER_DATA_DIR`/`DAILY_PLANNER_DB_PATH` gesetzten Ordner) – keine Cloud, keine Telemetrie, keine externen Schriften/CDNs.
- Passwörter werden nur als PBKDF2-HMAC-SHA256-Hash mit zufälligem Salz gespeichert, nie im Klartext. Sitzungstokens sind zufällig (32 Byte), stehen nur im HttpOnly-/SameSite=Lax-Cookie und werden in der DB nur als SHA-256-Hash abgelegt; Abmelden löscht die Sitzung. Bei HTTPS (`Secure`) wird das Cookie nur über HTTPS gesendet.
- **Grenzen:** Kein E-Mail-Versand, keine Passwort-Zurücksetzung (Passwort vergessen = Konto lokal nicht mehr zugänglich), kein Rate-Limit/Brute-Force-Schutz, keine Zwei-Faktor-Anmeldung. Wer Zugriff auf den PC oder Datenordner hat, kann die SQLite-Dateien lesen. Über `http://` im LAN (z. B. `0.0.0.0`) gehen Login-Daten unverschlüsselt durchs Netz – nur im eigenen Heim-WLAN nutzen.
- Die lokale KI sendet den Planerkontext des gewählten Tages an die konfigurierte Ollama-Instanz (Standard `http://localhost:11434`). Nur wenn `DAILY_PLANNER_OLLAMA_URL` auf eine andere Adresse gesetzt wird, gehen diese Daten dorthin.
- Demo-Daten sind **frei erfunden** und werden nur mit `DAILY_PLANNER_SEED_DEMO=1` in eine leere Konto-DB geschrieben.
- Repository enthält keine Datenbank, keine echten Gesundheitsdaten, keine Tokens und keine `.env`-Datei.
- Kein Medizinprodukt: Werte dienen nur der persönlichen Übersicht.

`[PLATZHALTER: Demo-GIF]`
