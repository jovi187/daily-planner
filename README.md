# daily-planner

**Lokaler Daily Planner als mobile-first PWA: Tages-Aufgaben, abhakbare Tages-Boxen, Tag- und Wochenansicht, Mental-Health-Check-in sowie Apple-Watch-Schlafimport mit Health-Tracker (Schritte, Wasser, Bewegung, optional Ruhepuls und Gewicht).**

> **KI-Hinweis:** Bauart `KI-Agent-Workflow`. Idee, Aufgabenstellung, Prompt-Steuerung und Prüfung: Jonas Jovanovic. Code, Tests und Dokumentation: KI-generiert mit Freebuff und geprüft.

Persönliches Tracking- und Wohlfühl-Tagebuch – **kein Medizinprodukt**, keine Diagnose und kein Ersatz für ärztlichen Rat.

`[PLATZHALTER: Demo-GIF]`

## Architektur in 4 Zeilen

- `src/DailyPlanner.Core`: Modelle, Validierung, Apple-Health-XML-Parser (`AppleHealthXmlParser`), Auswertung (`PlannerStats`) und SQLite-Speicher (`PlannerStore`, `Microsoft.Data.Sqlite`).
- `src/DailyPlanner.Api`: .NET 9 Minimal API mit REST-Endpunkten, Import-Token-Schutz und Ausliefern der PWA aus `wwwroot/`.
- `wwwroot/`: reines HTML/CSS/JS ohne Build-Tool, ohne externe CDNs und ohne `innerHTML` mit Nutzereingaben; Manifest, Icons und Service Worker cachen nur die statische App-Shell, nie `/api/`-Antworten.
- `tests/DailyPlanner.Core.Tests`: xUnit-Tests (Validierung, Token-Schutz, Upserts, XML-Aggregation mit Inline-XML, Wochen-Streaks/Durchschnitte, Demo-Seed).

## Was die App kann

- **Tag:** Aufgaben hinzufügen, abhaken, löschen; Tages-Boxen (Habits) abhaken; Schlaf-Karte des Tages (Dauer, Phasen, Quelle); kompakte **Health-Karte** mit Schritten, Wasser inkl. `+250 ml`-Button, Bewegungsminuten, optional Ruhepuls und Gewicht (manuell speicherbar); Check-in mit Stimmung, Energie, Stress (je 1–5) und Notiz.
- **Woche:** Mo–So-Matrix der Boxen mit Streak und Wochenzähler, Kennzahlen-Kacheln (Ø Schlaf, Ø Stimmung/Energie, Aufgaben, Schritte/Wasser/Bewegung gesamt, Ø Ruhepuls/Gewicht), SVG-Balkendiagramme für Schlaf, Schritte und Wasser, offene Aufgaben der Woche.
- **Mental Health:** Check-in-Verlauf (30 Tage) und Vergleich Schlafdauer vs. Stimmung/Energie (Nächte unter bzw. ab dem eigenen Schlaf-Schnitt) – klar als persönliches Wohlfühl-Tagebuch gekennzeichnet.
- **Import/Setup:** Beispiel-JSON, Kurzanleitung iOS-Kurzbefehl, Upload für `export.xml` (mit Größenwarnung), manuelle Schlaf-Eingabe, JSON-Export aller Daten.
- **Datenmodell (SQLite):** `tasks`, `habits`, `habit_logs`, `sleep_logs` (Upsert nach Datum + Quelle), `health_logs` (Datum, `steps`, `water_ml`, `active_minutes`, optional `resting_hr`, `weight_kg`, Quelle; Upsert nach Datum + Quelle), `checkins` (Upsert nach Datum).
- **Health-Zusammenführung pro Tag:** Quellen werden feldweise gemischt (Priorität `manual` > `apple-watch` > `apple-health-xml`). So ergänzen sich z. B. Wasser aus manueller Eingabe und Schritte vom Kurzbefehl. Beim Schlaf wird pro Tag der zuletzt aktualisierte Eintrag angezeigt.

## Schnellstart (0 €, lokal, ohne Secrets im Repo)

Voraussetzung: .NET 9 SDK.

```bash
dotnet run --project src/DailyPlanner.Api -c Release
# App: http://localhost:5180
```

- Die SQLite-Datei liegt standardmäßig unter `runtime-data/daily-planner.db` im Repo-Root (per `.gitignore` ausgeschlossen, niemals `data/`).
- **Demo-Daten** (frei erfunden) nur auf Wunsch und nur in eine leere DB: `DAILY_PLANNER_SEED_DEMO=1` vor dem Start setzen.
- **Bindung:** Standard ist `http://localhost:5180` (nur PC). Für das iPhone im Heim-WLAN siehe unten.

| Umgebungsvariable | Bedeutung |
| --- | --- |
| `DAILY_PLANNER_IMPORT_TOKEN` | Geheimer Token für alle Import-Endpunkte. Fehlt er, antworten diese mit `503` (fail-closed). |
| `DAILY_PLANNER_DB_PATH` | Eigener Pfad zur SQLite-Datei. |
| `DAILY_PLANNER_DATA_DIR` | Eigener Datenordner (statt `runtime-data/`). |
| `DAILY_PLANNER_SEED_DEMO` | `1`/`true` füllt eine leere DB mit erfundenen Demo-Daten. |
| `DAILY_PLANNER_MAX_XML_MB` | Upload-Limit für `export.xml` in MB (Standard 8, erlaubt 1–100). |
| `ASPNETCORE_URLS` | z. B. `http://0.0.0.0:5180` für Heim-WLAN-Zugriff. |

## Tests & Prüfung

```bash
dotnet build DailyPlanner.sln -c Release
dotnet test DailyPlanner.sln -c Release
```

Gemessen am 29.12.2026 (lokal, Windows, .NET SDK 9.0.304):

- Release-Build: 0 Warnungen, 0 Fehler.
- xUnit: **45/45 Tests grün** (Schlaf-/Health-JSON-Validierung, Token-Schutz 200/401/503, Duplikat-Upserts für Schlaf und Health, manuelle Health-Mischung, XML-Parsing inkl. Tages-Summierung Schritte/Ruhepuls und DTD-Abwehr, Wochen-Streaks/Durchschnitte/Summen, Mental-Trend, Export, Demo-Seed).
- Live-API-Check per `curl` gegen temporäre DBs außerhalb des Repos: **74/74 Prüfungen grün** (CRUD, gültiger + doppelter Schlaf- und Health-Import, fehlender/falscher Token → 401, ohne konfiguriertes Token → 503, ungültiges JSON → 400, kleines XML inkl. doppeltem Upload und DTD → 400, zu großer Upload → 413, `manifest.webmanifest` mit `application/manifest+json`, SW und Icons je `200`, Export mit Download-Header); Temp-DBs danach gelöscht.
- `node --check` für `app.js` und `sw.js`: OK. Keine externen URLs/CDNs, keine `innerHTML`/`eval`-Aufrufe im Frontend.
- **Nicht geprüft (offen):** Browser-Klicktest der Oberfläche (kein Headless-Browser/Playwright vorhanden), echte iPhone-PWA-Installation, echter iOS-Kurzbefehl, echter Apple-Health-Export. UI-Optik und iPhone-Verhalten sind daher unbesehen.

## REST-API (Auszug)

| Methode & Pfad | Zweck |
| --- | --- |
| `GET /api/day/{date}` | Tag: Aufgaben, Boxen, Schlaf, Health, Check-in |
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
| `GET /api/export` | Alle Daten als JSON-Download |

🔒 = `DAILY_PLANNER_IMPORT_TOKEN` nötig, als Header `X-Import-Token: <TOKEN>` oder `Authorization: Bearer <TOKEN>`. Ohne gesetzten Token: `503`; fehlend/falsch: `401`.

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

Pflicht beim Schlaf-JSON sind `date` (`YYYY-MM-DD`) und `durationMinutes` (1–1440); `source` ist optional (Standard `apple-watch`). Beim Health-JSON sind `date` und mindestens einer der Werte `steps` (0–200000), `waterMl` (0–10000), `activeMinutes` (0–1440), `restingHr` (20–250), `weightKg` (20–400) nötig.

## Apple-Watch-Schlafimport per iOS-Kurzbefehl

1. **PC und iPhone im selben WLAN** verbinden. API auf dem PC für das Heim-WLAN starten:

   ```bash
   # Git Bash
   DAILY_PLANNER_IMPORT_TOKEN="DEIN_LANGES_TOKEN" ASPNETCORE_URLS="http://0.0.0.0:5180" \
     dotnet run --project src/DailyPlanner.Api -c Release
   ```

   > **Warnung:** `0.0.0.0` öffnet die App für alle Geräte im lokalen Netz, ohne HTTPS. Nur in einem vertrauenswürdigen Heim-WLAN nutzen, ein langes Token setzen und Windows-Firewall nur für private Netze erlauben. Danach wieder auf `localhost` zurückstellen.
2. In der **Kurzbefehle-App** einen neuen Kurzbefehl anlegen.
3. Aktion **„Health-Samples suchen“** (Find Health Samples): Typ Schlafanalyse, Zeitraum letzte Nacht, Werte der Schlafphasen bzw. „Asleep“. Die Dauer je Sample (Ende minus Start) in Minuten summieren.
4. Mit der Aktion **„Text“** ein JSON wie das Beispiel bauen (`date` = heutiges Datum, `durationMinutes` = Summe). Optional `steps`, `activeMinutes`, `restingHr`, `weightKg` aus Health-Samples derselben Aktion ergänzen.
5. Aktion **„Inhalte von URL abrufen“**: `POST` auf `http://<PC-IP>:5180/api/sleep/import`, Header `Content-Type: application/json` und `X-Import-Token: DEIN_TOKEN`, Anfrageinhalt = JSON-Text.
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

1. App auf dem iPhone in **Safari** öffnen (`http://<PC-IP>:5180` im Heim-WLAN oder `http://localhost:5180` auf dem PC).
2. Teilen-Symbol → **„Zum Home-Bildschirm“** → Name bestätigen. Dank `manifest.webmanifest`, `apple-mobile-web-app-capable` und Apple-Touch-Icon startet sie im Standalone-Modus.
3. **Hinweis Offline:** Der Service Worker cacht nur die statische App-Shell. Er ist nur in sicheren Kontexten aktiv (auf dem PC via `http://localhost` oder generell mit HTTPS); über `http://<PC-IP>` zeigt das iPhone die App, lädt die Shell aber ohne Service-Worker-Cache. Die Daten selbst kommen immer von der lokalen API auf dem PC – ohne PC/Server sind sie nicht erreichbar.

## Datenschutz

- Alle Daten liegen ausschließlich in der lokalen SQLite-Datei (`runtime-data/daily-planner.db` bzw. `DAILY_PLANNER_DB_PATH`) – keine Cloud, kein Konto, keine Telemetrie, keine externen Schriften/CDNs.
- Demo-Daten sind **frei erfunden** und werden nur mit `DAILY_PLANNER_SEED_DEMO=1` in eine leere DB geschrieben.
- Repository enthält keine Datenbank, keine echten Gesundheitsdaten, keine Tokens und keine `.env`-Datei.
- Kein Medizinprodukt: Werte dienen nur der persönlichen Übersicht.

`[PLATZHALTER: Demo-GIF]`
