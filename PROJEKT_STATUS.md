# PROJEKT_STATUS.md – Schnack

> Lebendige Status-Übersicht: aktueller Arbeitsstand und offene Punkte. Architektur und Konventionen stehen in `CLAUDE.md`.

**Stand:** 22. August 2026
**In Arbeit (13.12.2026):** Parakeet Ultra als zweite Erkennung, Plan `docs/superpowers/plans/2026-12-13-parakeet-ultra.md`, Branch `feature/parakeet-ultra` (v1.8.0, Handtest vor dem Merge von `main` bestanden, Pull Request offen).
**In Arbeit (14.12.2026):** Abo-Zugang über lokale CLIs und Grok als dritter Dienst, Spec `docs/specs/2026-12-13-abo-zugang-cli.md`. Codex-, Claude- und Grok-CLI gebaut und mit echten Läufen geprüft (Codex 3,5 s, Claude 1,8 s, Grok 8–13 s), 259 Tests grün, Handtest im Diktat offen. **Offen:** xAI-API erst mit Testschlüssel.
**Version:** siehe `<Version>` in `Schnack/Schnack.csproj`
**Repo:** `ha-lamb/Schnack` (**public** seit 19.08.2026, MIT), `main` synchron
**Build/Tests:** grün (167 Tests), keine Warnungen
**Release:** **v1.6.2 (22.08.2026)** — zwei Fehlerbehebungen: halluzinierte Floskeln auf Stille, Zombie-Prozess beim Beenden; keine offenen Feature-Wünsche
**Vorgänger:** v1.6.2. **Aktuell veröffentlicht:** v1.7.0 (13.12.2026). Das Full-Paket der **jeweils letzten** Version bleibt in `releases/` als Delta-Basis erhalten — derzeit `Schnack-1.7.0-full.nupkg`.

---

## Aktueller Zustand

Die App ist funktional komplett und im Alltagsgebrauch. Was sie ausmacht:

- **Zwei Schichten statt Backend-Wahl.** Die Spracherkennung läuft **immer** lokal über Whisper.net; die Nachbearbeitung (Glätten, Übersetzen) liegt optional darüber und braucht OpenAI oder Anthropic Claude. Ohne Zugangsschlüssel arbeitet Schnack vollständig offline und fügt den Rohtext ein. Die Regel dafür steht an genau einer Stelle: `SmoothingPolicy.IsActive` = Schalter **und** hinterlegter Schlüssel.
- **Übersetzt wird ausschließlich vom KI-Dienst.** Ohne aktive Glättung bietet die Oberfläche nur die beiden reinen Diktiersprachen an. Der Diktat-Modus wird **allein über das Tray-Menü** gesetzt — im Einstellungsdialog wäre er redundant und am falschen Ort.
- **Bedienpfade:** globaler Hotkey und schwebender Aufnahme-Knopf. Das Tray-Menü steuert Diktat-Modus, Einstellungen, Update und Beenden.
- **Zweisprachig (DE/EN):** Oberflächensprache beim Erststart wählbar, Wechsel zur Laufzeit ohne Neustart. Fehlermeldungen laufen über `SchnackError`-Codes statt über Exception-Texte — Voraussetzung dafür, dass Übersetzungen keine Fehlerpfade brechen.
- **Vokabelliste** für Eigennamen und Fachbegriffe. Wirkt als Vorab-Kontext der Erkennung und — bei aktiver Glättung — zusätzlich als Schreibvorgabe im Nachbearbeitungs-Prompt.
- **Einstellungsdialog:** drei Reiter (Spracherkennung, Nachbearbeitung, Bedienung), fester Fußbereich, gemeinsame Stile in `Window.Resources`. Der Zugangsschlüssel steht neben dem Dienst, der ihn braucht.
- **Settings-Schema 4**, DPAPI-Secrets, Velopack-Installer mit Auto-Update über GitHub Releases.

### Leistung der Spracherkennung

Gemessen auf RTX 5070 Ti, `large-v3-turbo`, 26,9 s Audio:

| Konfiguration | Dauer | Realtime-Faktor |
|---|---|---|
| CPU | 6757 ms | 0,25 |
| **Vulkan** | **295 ms** | **0,011** |

Wortgleiches Transkript, Faktor 23. Das Vorladen beim Start nimmt dem ersten Diktat weitere 4749 ms ab. Zeitmessung und Realtime-Faktor stehen im Log — vorher gab es im Projekt keine einzige Messung.

### Glättung hielt sich nicht zurück (08/2026, v1.6.1)

Im Alltagsgebrauch kamen beim Glätten zunehmend inhaltliche Änderungen und Ergänzungen dazu. Ursache war **nicht** der Wortlaut der Prompts, sondern ein fehlender Parameter: `ClaudeService` setzte gar keine Temperatur, Anthropic legt ohne Angabe **1,0** an — das Maximum. Behoben durch Temperatur 0, Regeln im `system`-Feld, eingefasstes Transkript und entschärfte Prompts. Am echten Modell gegengeprüft: 168 Zeichen rein, 168 raus; eine diktierte Frage kommt korrigiert zurück statt beantwortet.

### Halluzinierte Floskeln auf Stille (08/2026, v1.6.2)

Nach dem Glättungs-Fix hängte Schnack „vielen Dank" an ein langes Diktat. Der erste Verdacht — wieder die Glättung — war **falsch**: Ein Gegentest mit 590 Zeichen nachrichtenartigem Text ergab dreimal identisch nichts Hinzugefügtes. Die Ursache liegt in der Spracherkennung, die auf sprachfreien Abschnitten Untertitel-Floskeln erfindet. Am Nachbau mit Raumklang reproduziert und über `SegmentFilter` behoben. Messwerte und die drei verworfenen Alternativen stehen in `CLAUDE.md`.

Lehre fürs nächste Mal: Erst reproduzieren, dann reparieren. Digitale Stille und weißes Rauschen lösen die Halluzination **nicht** aus — nötig war tiefpassgefiltertes Rauschen mit Netzbrummen, also echter Raumklang.

### Unsichtbarer Prozess nach dem Beenden (08/2026, v1.6.2)

„Schnack läuft bereits" beim Start, obwohl nichts zu sehen war — und es lief tatsächlich. Beim Beenden über das Tray-Menü warf `WhisperLocalTranscriptionService.DisposeAsync` eine `ObjectDisposedException`, weil der Container die Instanz wegen der beiden Weiterleitungs-Registrierungen mehrfach entsorgt. Die Ausnahme übersprang Mutex-Freigabe und `Shutdown(0)`; das Tray-Symbol war da schon weg, der Prozess blieb. Behoben an beiden Enden: `DisposeAsync` ist jetzt mehrfach aufrufbar, und `CleanupAndShutdown` gibt den Mutex im `finally` frei. Regressionstest in `ServiceRegistrationTests` — er schlug gegen den alten Stand fehl.

### Zwei Befunde, die man teuer neu entdecken würde

- **Turbo-Modelle übersetzen nicht.** `large-v3-turbo` ignoriert das Translate-Flag und liefert still die Quellsprache, während dieselbe Aufnahme mit `base` sauber übersetzt. Zusammen mit der Einschränkung, dass Whisper ohnehin nur ins Englische übersetzen kann, war das der Grund, die Übersetzung ganz dem KI-Dienst zu überlassen.
- **`SettingsViewModel.SaveSettings` darf `DictationLanguage` und `DefaultMode` nicht schreiben.** Sonst überschriebe jedes Speichern im Dialog die Tray-Wahl mit dem Stand vom Öffnen. Am laufenden Programm gegengeprüft.

### Fünf Fehler aus der Code-Analyse behoben (13.12.2026, released in v1.7.0)

Rohtext statt Verlust bei Fehlern der Nachbearbeitung (auch Timeout, vorher stumm) · Mikrofon-Startfehler sperrt die Aufnahme nicht mehr bis zum Neustart · kein Strg+V mehr ins falsche Fenster · Einstellungen aus dem Willkommensdialog wirken sofort. 173 Tests grün. **Noch am laufenden Programm zu prüfen:** Einfügen über die Zwischenablage, Willkommensdialog, Mikrofon während der Aufnahme abziehen.

### Zwischenablage ohne Win+V-Verlauf (13.12.2026, released in v1.7.0)

Alle Schreibzugriffe laufen über `ClipboardText.Set` und setzen die Windows-Ausschlussformate (Verlauf, Cloud-Sync, Clipboard-Manager). Anlass: Vergleich mit Handy. 174 Tests grün. **Noch am laufenden Programm zu prüfen:** mit `PreferClipboardFreeInsertion = false` diktieren, Text darf in Win+V nicht erscheinen.

### Schwebender Button nach Monitorwechsel unsichtbar (13.12.2026, released in v1.7.0)

Gespeicherte Position wurde ungeprüft übernommen. Jetzt Prüfung gegen die Monitore, Speichern nur nach dem Ziehen, DPI-Umrechnung beim Ziehen. 179 Tests grün. **Noch am laufenden Programm zu prüfen:** Monitorwechsel bei laufender App, Ziehen bei 125 %.

### Live-Vorschau (13.12.2026, released in v1.7.0)

Während der Aufnahme zeigt ein Fenster unten mittig den erkannten Text; eingefügt wird weiter erst am Ende. Spezifikation in `docs/specs/2026-12-13-live-vorschau.md`. 193 Tests grün. **Noch am laufenden Programm zu prüfen:** Takt und Lesbarkeit, Position auf beiden Monitoren, Fokus bleibt im Zielfeld, Klicks gehen durch, „Wird geglättet…“, Stille ohne „Vielen Dank.“, kein Text im Log.

### Abhängigkeiten aktualisiert (13.12.2026, noch nicht released, v1.7.1)

- Velopack und `vpk` von 0.0.1298 auf 1.2.161, beide gleich. vpk läuft jetzt direkt unter .NET 10, der `DOTNET_ROLL_FORWARD`-Notbehelf ist aus `build-release.ps1` entfernt. `vpk pack` bekommt `--runtime win-x64` (sonst nimmt vpk 1.x x86 an), `vpk upload` `--outputDir releases` (jetzt Pflicht). `SemanticVersion` liegt jetzt im Namensraum `Velopack`.
- Whisper.net 1.9.0 → 1.9.1. Die Sampling-Strategie wird jetzt per Action konfiguriert (`WithGreedySamplingStrategy(g => g.WithBestOf(1))`). Die Vulkan-DLL wächst um 10,7 MB, das Vollpaket von 33 auf 41 MB. Das erste Delta danach ist einmalig rund 20 MB groß.
- Microsoft.Extensions.* 10.0.0 → 10.0.16; Testpakete (Test.Sdk 18.13, xunit-Runner 4.0.2, coverlet 10.1.1, Moq 4.21).
- Probepaket 1.7.1 lokal gebaut: Delta gegen 1.7.0 entsteht, `releases.win.json` hat dasselbe Format wie bisher. **Noch nicht geprüft:** echtes Update einer installierten 1.7.0 auf eine Version mit Velopack 1.2 — erst beim nächsten Release möglich, danach in `%LocalAppData%\Schnack` die Velopack-Logs ansehen.
- Bewusst nicht aktualisiert: NAudio 3, NHotkey 4, Serilog 11/8, H.NotifyIcon 2.4 (Tray-Menü-Platzierung hängt an Interna).

## Offene Punkte

Aus der Analyse vom 13.12.2026 noch offen:

- Neuere OpenAI-Modelle lehnen vermutlich `max_tokens` und `temperature: 0` ab (nicht live getestet).
- `settings.json` wird nicht atomar geschrieben; eine kaputte Datei wird still mit Standardwerten überschrieben.
- Schließen-X im Einstellungsfenster: `Close()` in `OnClosing` wirft.
- Einstellungen mehrfach zu öffnen; Download nicht abbrechbar.
- Über-Dialog, Glättungs-Hinweis und README beschreiben die Glättung bzw. die Schichten falsch.
- Keine Regelsätze für `main`/`v*`, keine CI, `build-release.ps1` ohne `dotnet test`.
- Kleineres: Knopf-Drag bei Skalierung, Netzfehler ohne Retry, Mikrofon als Index gespeichert, toter Code.

Älteres, bewusst liegengelassen:

- **Kein Rückschritt auf ältere Versionen.** Nach der Schema-4-Migration kennt eine ältere Schnack-Version das Feld `aiService` nicht und fiele auf die dort noch vorhandene Cloud-Spracherkennung zurück. Velopack bewegt sich praktisch nur vorwärts, deshalb nicht abgesichert.
- Das Whisper-Modell (1,6 GB) liegt im **Roaming**-Profil (`%APPDATA%`). Fachlich gehörte es nach `%LocalAppData%`; das Verschieben bestehender Dateien wäre eine eigene Änderung mit eigenem Risiko.
- Der Modell-Download nutzt den namenlosen `HttpClient` mit 100 s Standard-Timeout — für 1,6 GB auf langsamer Leitung zu knapp. Kein Resume, kein Abbrechen.
- Ob Beam Search gegenüber Greedy lohnt, ist nicht gegengemessen. Ohne Glättung wiegt Erkennungsgenauigkeit schwerer als sonst.
- Sprachwechsel im Einstellungsdialog wirkt erst beim nächsten Öffnen (Texte kommen über `{x:Static}`).
- `SaveAsync`-Fehler der Settings sind nur im Log sichtbar (fire-and-forget).
- Theoretisches Schreibrennen zwischen Floating-Button-Positionsspeicherung und Settings-Dialog (last-write-wins, praktisch irrelevant).
- `ClaudeProcessResult` heißt anbieterlastig, wird aber von allen Nachbearbeitungs-Diensten geliefert (Umbenennung wäre Geschmacksfrage).

### Erledigt

- [x] Erster GitHub-Release (v1.3.2, 19.08.2026).
- [x] Repo public gestellt (19.08.2026) — In-App-Update-Check damit funktionsfähig.
- [x] Update-Mechanismus verifiziert (20.08.2026): v1.3.2 → v1.5.1 über Benachrichtigung, Delta-Download (116 KB) und Neustart.
- [x] **Update auf v1.6.0 verifiziert (21.08.2026):** Sprung von der installierten v1.5.1 durchgelaufen — samt Settings-Migration auf Schema 4 im echten Update-Pfad. Das Delta war mit 28 MB ausnahmsweise fast so groß wie ein Vollpaket, weil die Vulkan-Runtime komplett neu dazukam.
- [x] **v1.6.1 veröffentlicht und Update verifiziert (22.08.2026):** Delta wieder klein — **63 KB**, weil Velopack nur 6 von 62 Dateien patchen musste. Damit ist belegt, dass der 28-MB-Ausreißer einmalig war.
- [x] **v1.6.2 veröffentlicht (22.08.2026):** Delta 62 KB, 6 von 62 Dateien gepatcht — dieselbe Größenordnung wie bei v1.6.1.
- [x] **Veraltete Worktree-Kopie entfernt (22.08.2026):** 25 MB unter `.claude/worktrees/`. Der Branch enthielt noch einen ungenutzten Fix — der lokalisierte Hotkey-Fehlertext in `App.OnSettingsRequested` — der vorher nach `main` übernommen wurde; der Rest des Branches (Versionsstand 1.5.2) war überholt.

---

## Tooling-Setup

- **Code:** VS Code + Claude Code (Plan-Mode + Accept-Edits), Ordner `C:\Dropbox\Cowork\Schnack`
- **Issues:** GitHub Issues per GitHub-MCP (Classic-PAT mit `repo`-Scope) — derzeit keine offenen
- **Update-Verteilung:** Velopack über GitHub Releases

## Chat-Konvention

- **Hauptchat** beginnt mit `HUB - <Thema>`: Strategie, Übersicht, „was als Nächstes".
- **Nebenchats** mit sprechenden Titeln ohne Emoji (z.B. `Bugfix Settings-Crash`).
- Vor inhaltlicher Antwort in jedem Chat: diese Datei lesen; wichtige Erkenntnisse hierher zurückschreiben.
- Konkrete Specs als Markdown-Datei ins Repo, nicht im Chat lassen.
