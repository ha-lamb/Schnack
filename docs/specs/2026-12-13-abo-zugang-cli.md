# Spezifikation: Abo-Zugang über lokale CLIs, dritter Dienst Grok

Stand: 13.12.2026, aufgenommen im Grilling mit Hauke.

## Anlass

Glätten und Übersetzen brauchen heute einen API-Schlüssel (OpenAI oder Anthropic). Hauke hat Abos (Claude, ChatGPT, Grok über Cursor) und möchte diese alternativ nutzen. Grok kommt als dritter Dienst dazu.

## Vorbild und Rechtslage

- **Orca** (lokal im installierten `app.asar` geprüft) startet die unveränderten CLIs `claude`, `codex` und `grok` in eigenen Terminals. Die Prompts laufen über die Anmeldung der jeweiligen CLI. Abo-Tokens liest Orca nur für die Nutzungsanzeige, zum Beispiel über `api.anthropic.com/api/oauth/usage` und `chatgpt.com/backend-api/wham/usage`.
- **Anthropic** ([Legal and compliance](https://code.claude.com/docs/en/legal-and-compliance)) untersagt Drittanbietern, einen Claude.ai-Login anzubieten, Anfragen über die Abo-Zugangsdaten ihrer Nutzer zu leiten oder Tokens zu speichern. Ausdrücklich nicht betroffen ist, dass ein Nutzer sich mit seinem eigenen Abo an der unveränderten Claude-Code-Binary anmeldet. Schnack ruft deshalb nur die installierte, vom Nutzer selbst angemeldete CLI auf. Schnack fasst nie ein Token an. `claude setup-token` ist ausgeschlossen.
- Aufrufe mit `claude -p` zählen gegen die normalen Abo-Limits ([Support-Artikel](https://support.claude.com/en/articles/15036540-use-the-claude-agent-sdk-with-your-claude-plan)).
- Die Nutzungsbedingungen von OpenAI (Codex) und xAI/Cursor (Grok) sind nicht geprüft. Für die Automatisierung empfiehlt die OpenAI-Doku API-Schlüssel.

## Gemessen (13.12.2026, kurzer Satz)

| Nr. | Weg | Dauer |
|---|---|---|
| 1 | `claude -p`, Haiku, abgeschottet | 4,1 s und 7,9 s |
| 2 | `grok -p`, Grundeinstellung, nicht abgeschottet | 11,1 s |
| 3 | `codex exec` | nicht gemessen, nicht installiert |

Ein abgeschotteter `claude -p`-Lauf mit `--tools "" --strict-mcp-config --setting-sources "" --no-session-persistence` lädt laut Debug-Log `Registered 0 hooks from 5 plugins`, also keine Nutzer-Hooks, und meldet `project memory is off`.

## Änderungen nach dem Review (14.12.2026)

Fable-5.2-Review und Haukes Entscheidungen. Diese Punkte gehen den Festlegungen unten vor; Einzelheiten in `CLAUDE.md`, Abschnitt „CLI-Zugang“.

| Nr. | Punkt | Änderung |
|---|---|---|
| 1 | Erststart (Nr. 13) | Entfällt. Der Erststart wählt nie eine CLI; der CLI-Weg ist ausdrückliches Opt-in im Dialog. |
| 2 | Codex | Nach Installation geprüft und gebaut (14.12.2026). System-Prompt über `-c model_instructions_file`, Klartext-Ausgabe, Fehler über den Exit-Code. |
| 3 | Fehlercodes | Nur `CliTimeout` und `CliFailed`. Feinere Codes erst bei belegter fester Kennung in der JSON-Ausgabe. |
| 4 | System-Prompt | Als Temp-Datei (`--system-prompt-file`), sofort gelöscht; Transkript über stdin. Grund: npm-`.cmd`-Shim. |
| 5 | Ausgabe | Nur `--output-format json`, Felder `result`/`is_error`, getrimmt. |
| 6 | Grok-Modell | Vorbelegung `grok-4.6`: `grok-4.7` über Cursor übergeht den System-Prompt (gemessen 14.12.2026, 54 s). |
| 7 | Settings | `openAiUseCli`, `codexCliModel`, `claudeUseCli`, `claudeCliModel`, `grokCliModel`; rein additiv, Schema 4. |
| 8 | Neustart | Entfällt: die CLI-Suche liest Benutzer- und System-PATH aus der Registry. |

## Festlegungen

| Nr. | Punkt | Festlegung |
|---|---|---|
| 1 | Wartezeit | Der CLI-Weg ist eine wählbare Alternative, der API-Weg bleibt. Die längere Wartezeit (4–11 s) ist akzeptiert. |
| 2 | Zielgruppe | Offizielles Feature im öffentlichen Release. Standard: aus. Hinweis im Dialog: „Eigene CLI, eigenes Abo, auf eigene Verantwortung.“ Schnack bietet keinen eigenen Login an und speichert kein Token. |
| 3 | Bedienmodell | Zwei getrennte Wahlen: **Dienst** (OpenAI, Claude, Grok) und **Zugang** (API-Schlüssel, angemeldete CLI). Der Zugang wird für jeden Dienst einzeln gespeichert. |
| 4 | Welche CLIs | Claude (`claude`), ChatGPT (`codex`), Grok (`grok`). |
| 5 | Grok | Grok läuft vorerst nur über die CLI. Den xAI-API-Weg gibt es erst, wenn ein Schlüssel zum Testen da ist. Er wäre dann ein weiterer Endpunkt am OpenAI-Dienst. |
| 6 | Fehlerfall | Fehlt die CLI, ist sie abgemeldet oder ist das Limit erreicht, fügt Schnack den Rohtext ein und nennt den Grund. Schnack wechselt nie still auf einen bezahlten API-Schlüssel. |
| 7 | Fehlende CLI | Schnack erkennt, ob die CLI fehlt, und zeigt den Installations- und Anmeldebefehl an, zum Beispiel `npm i -g @openai/codex` und `codex login`. Schnack installiert nichts selbst. |
| 8 | Prozessmodell | Für jedes Diktat ein CLI-Aufruf. Einen dauerhaft laufenden Prozess (stream-json) gibt es erst, wenn die Wartezeit im Alltag stört. |
| 9 | Abschottung | Ohne Werkzeuge, ohne MCP, ohne Nutzer-Einstellungen und Hooks, ohne gespeicherte Sitzung. Arbeitsordner ist ein leerer Ordner `%TEMP%\Schnack\cli`. Der Prompt geht über stdin, nie als Argument (Länge, Quoting, Prozessliste). Für Claude ist das belegt (siehe oben). Für Codex und Grok wird es beim Bau geprüft. |
| 10 | Umgebung | `ANTHROPIC_API_KEY` wird für den `claude`-Unterprozess entfernt, sonst rechnet die CLI über die API statt über das Abo ab. Für `codex` wird `OPENAI_API_KEY` entfernt, für `grok` `XAI_API_KEY`, falls die CLIs das ebenso handhaben (beim Bau prüfen). |
| 11 | Modellwahl | Ein freies Modellfeld für jeden CLI-Weg. Vorbelegung: Claude `claude-haiku-4-5`, Codex und Grok leer (= Grundeinstellung der CLI). |
| 12 | Zeitlimit | 30 s. Danach bricht Schnack den Prozess samt Unterprozessen ab, fügt den Rohtext ein und zeigt eine Meldung. |
| 13 | Erststart | Reihenfolge: OpenAI-Schlüssel, dann Anthropic-Schlüssel, dann angemeldete CLI in der Reihenfolge Claude, Codex, Grok. Ohne alles bleibt die Glättung aus. |
| 14 | Datenschutz | README und `PRIVACY.md`: Beim CLI-Weg geht das Transkript über die jeweilige CLI an den Anbieter, unter dessen Bedingungen und Abo-Limits. Grok über eine Cursor-Anmeldung läuft zusätzlich über Cursor. |
| 15 | Dialog | Dienst: OpenAI · Claude · Grok. Darunter Zugang: API-Schlüssel · Angemeldete CLI (Abo). Bei Grok ist nur die CLI wählbar. Neben dem Zugang steht der Status, zum Beispiel „CLI gefunden“ oder „nicht installiert: `<Befehl>`“. |

## Umsetzung (Skizze)

- `AiService` bekommt `Grok` (`"grok"`). `AppSettings` bekommt den Zugang je Dienst und die drei CLI-Modellfelder. Alle Felder sind additiv, `SettingsSchema` bleibt bei 4.
- Neuer Dienst `CliPostProcessingService : IPostProcessingService`, keyed je Dienst und Zugang. Das Programm, die Argumente und die zu entfernenden Umgebungsvariablen kommen aus einer kleinen Tabelle je CLI. Der Prompt kommt wie bisher aus `DictationPrompts.Build`: `System` geht als System-Prompt-Flag, `UserContent` über stdin.
- `SmoothingPolicy`: Aus „Schlüssel vorhanden“ wird „Zugang verfügbar“. Das heißt Schlüssel vorhanden oder CLI gefunden. Das Ergebnis bleibt an einer einzigen Stelle.
- CLI-Erkennung: Die Programmdatei wird im `PATH` gesucht. Ob die CLI angemeldet ist, prüft Schnack erst beim Aufruf, weil ein Probe-Aufruf zu langsam wäre.
- Neue `SchnackError`-Codes: `CliMissing`, `CliNotLoggedIn`, `CliTimeout`. Limit-Meldungen bildet Schnack auf `RateLimit` ab, soweit sie sich am Exit-Code oder an einer festen Kennung erkennen lassen. Fehlertexte werden nie geloggt (Logging-Verbote).
- Logs: nur Programm, Modell, Exit-Code und Dauer. Nie stdin, stdout oder stderr.
- Tests: Argument-Aufbau je CLI, Umgebungsbereinigung, Zeitlimit, Policy und Erststart-Reihenfolge.

## Nicht im Umfang

- xAI-API (siehe Nr. 5).
- Eigene OAuth-Anbindung, Token-Speicherung, `claude setup-token`.
- Anzeige der Abo-Nutzung.
- Dauerhaft laufender CLI-Prozess (siehe Nr. 8).
- Automatische Installation von CLIs.

## Vor dem Bau prüfen

- Flags für Abschottung, System-Prompt, stdin und Modellwahl bei `codex exec` und `grok -p`.
- Ob `grok -p` mit `--system-prompt-override` und `--tools ""` schneller wird als die gemessenen 11 s.
- Wie die drei CLIs „nicht angemeldet“ und „Limit erreicht“ melden (Exit-Code, Kennung in stderr).
