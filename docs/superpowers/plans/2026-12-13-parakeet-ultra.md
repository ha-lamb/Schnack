# Parakeet Ultra als zweite Erkennung Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** In den Einstellungen zwischen Whisper (Standard) und Parakeet Ultra als lokaler Spracherkennung wählen.

**Architecture:** `ITranscriptionService` bleibt die einzige Schnittstelle zum Orchestrator. Ein neuer `SelectingTranscriptionService` wählt je Aufruf nach Einstellung zwischen dem vorhandenen Whisper-Dienst und einem neuen Parakeet-Dienst. Kein Keyed DI, keine Änderung an der State-Machine.

**Tech Stack:** `org.k2fsa.sherpa.onnx` 2.0.4 (Apache 2.0, CPU), Modell `chrmongeau/sherpa-onnx-nemo-parakeet-ultra-int8` (CC BY 4.0).

**Spec:** keine eigene Datei. Grundlage: Messungen mit `tools/ParakeetTest` am 13.12.2026.

## Global Constraints

- Whisper bleibt Standard. Bestehende Einstellungen ändern sich nicht, `SettingsSchema` bleibt 4.
- Audio verlässt das Gerät nie.
- Vokabular-Gewichtung fest 4.0 (gemessen: 3 von 4 Begriffen; 1,5 und 2,5 treffen weniger).
- Neue Texte in beide `.resx` und `Localization/Strings.cs`.
- Keine Transkripte und keine Vokabular-Begriffe ins Log.
- `dotnet build` und `dotnet test` grün, keine neuen Warnungen.
- **Nicht committen.** Nutzer committet selbst (`CLAUDE.md`).
- Neues NuGet-Paket ist mit diesem Plan beantragt.

## Voraussetzung

Die Live-Vorschau (`docs/specs/2026-12-13-live-vorschau.md`) liegt noch uncommittet im Arbeitsverzeichnis und wird in einer anderen Sitzung gebaut. **Erst beginnen, wenn sie fertig und committet ist.** Beide ändern `ITranscriptionService`, `WhisperLocalTranscriptionService`, `AppSettings`, Einstellungsdialog und Texte.

## Review Focus

- Leere oder sehr kurze Aufnahme: „Keine Sprache erkannt“, kein Absturz (Whisper stürzte im Messtest nativ ab). Test in Task 4.
- Stille oder Raumrauschen mit Parakeet: kein erfundener Text. Parakeet hat keinen `SegmentFilter`. Handtest in Task 1.
- Vokabular-Begriff mit `:` oder Zeichen, die das Modell nicht kennt (`@`, Emoji): Diktat läuft trotzdem. Test und Handtest in Task 3.
- Abgebrochener oder beschädigter Download: Modell gilt nicht als vorhanden. Test in Task 2.
- Wechsel der Erkennung oder des Vokabulars ohne Neustart: wirkt beim nächsten Diktat. Tests in Task 3 und 4.

---

### Task 1: Freigabe-Messung (vor jedem Code)

**Files:** keine Änderung an der App.

- [ ] **Step 1:** Hauke nimmt mit `dotnet run --project tools/ParakeetTest` auf: (a) Diktat über 60 s mit Denkpausen, (b) drei kurze, leise Sätze, (c) 5 s nur Raumgeräusch.
- [ ] **Step 2:** Ergebnis gegen Whisper lesen.

Bestanden, wenn: in (a) fehlt kein Satzteil (Wortzahl höchstens 5 % unter Whisper), in (b) kein englischer Text, in (c) Parakeet liefert nichts.
Scheitert (a): Plan anhalten. Auswege sind Stückelung an Pausen oder das fp32-Modell (2,5 GB). Scheitert (c): vor Task 3 eine Stille-Erkennung nach Pegel festlegen.

### Task 2: Modell-Download

**Files:**
- Create: `Schnack/Services/Internal/FileDownload.cs`, `Schnack/Services/ParakeetModelDownloadService.cs`
- Modify: `Schnack/Services/WhisperModelDownloadService.cs` (Ladeschleife nach `FileDownload` ziehen)
- Test: `Schnack.Tests/ParakeetModelDownloadServiceTests.cs`

**Interfaces:**
- Produces:
  - `static Task FileDownload.ToFileAsync(HttpClient client, string url, string destPath, string? sha256, IProgress<double>? progress, CancellationToken ct)`. Schreibt nach `.tmp`, prüft, verschiebt. Falsche Prüfsumme: `.tmp` löschen, `InvalidDataException`.
  - `IParakeetModelDownloadService { string ModelDirectory { get; } bool IsModelDownloaded(); Task DownloadModelAsync(IProgress<double>? progress = null, CancellationToken ct = default); }`
- Ziel: `%APPDATA%\Schnack\models\parakeet-ultra-int8\`
- Quelle: `https://huggingface.co/chrmongeau/sherpa-onnx-nemo-parakeet-ultra-int8/resolve/main/<Datei>`

| Nr. | Datei | Bytes | SHA-256 |
|---|---|---|---|
| 1 | `encoder.int8.onnx` | 652282328 | `1a6742994c486e39c4f97c0843ccb3ecc1653f76bc5daaa63473189c4d3230c5` |
| 2 | `decoder.int8.onnx` | 11845275 | `94373c6405c8149d1c9d1e9862514e0e3e88dab1c7de18fac9d5df9c6ba5efdd` |
| 3 | `joiner.int8.onnx` | 6355277 | `8a71aaccfdba3d451775507a889afd2257d2e754463fd81095a8c8f290f924c2` |
| 4 | `tokens.txt` | 93939 | `d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d` |

Die Prüfsummen schützen gegen geänderte Dateien beim Drittanbieter.

- [ ] **Step 1: Tests** (HTTP über Attrappen-Handler)
  - `ToFile_WrongHash_ThrowsAndLeavesNoFile`: `Assert.ThrowsAsync<InvalidDataException>`, weder Ziel noch `.tmp` existiert.
  - `ToFile_CorrectHash_WritesFile`.
  - `IsModelDownloaded_MissingOneFile_False`.
- [ ] **Step 2:** `dotnet test --filter Parakeet`, erwartet: Fehler.
- [ ] **Step 3:** Implementieren. `IsModelDownloaded` prüft Existenz aller vier Dateien (Prüfsumme nur beim Laden). Fortschritt über die Summe der Bytes.
- [ ] **Step 4:** `dotnet test`, erwartet: grün.

### Task 3: Parakeet-Dienst

**Files:**
- Modify: `Schnack/Schnack.csproj` (`org.k2fsa.sherpa.onnx` 2.0.4), `Schnack/Models/SchnackError.cs` (`ParakeetModelMissing`)
- Create: `Schnack/Services/ParakeetTranscriptionService.cs`, `Schnack/Services/Internal/ParakeetVocabulary.cs`
- Test: `Schnack.Tests/ParakeetVocabularyTests.cs`

**Interfaces:**
- Consumes: `IParakeetModelDownloadService`, `VocabularyPrompt.Normalize`
- Produces:
  - `ParakeetTranscriptionService : ITranscriptionService, IWhisperWarmup`
  - `static string[] ParakeetVocabulary.Hotwords(IEnumerable<string> terms)`: normalisiert, ersetzt `:` durch Leerzeichen.
  - `static IEnumerable<string> ParakeetVocabulary.BpeVocab(IEnumerable<string> tokenLines)`: `"▁the 5"` wird `"▁the\t-5"`, `<blk>` entfällt.

Vorlage für die sherpa-Konfiguration: `AddParakeet` in `tools/ParakeetTest/Program.cs`. Werte: `ModelType = "nemo_transducer"`, `NumThreads = min(8, Kerne)`. Ohne Vokabular `greedy_search`. Mit Vokabular `modified_beam_search`, `HotwordsScore = 4.0f`, `ModelingUnit = "bpe"`.

Der Recognizer wird gecacht; Cache-Schlüssel ist die zusammengefügte Hotword-Liste. `Decode` läuft in `Task.Run` hinter einem `SemaphoreSlim`. `Decode` ist nicht abbrechbar: `ct` davor und danach prüfen. `DisposeAsync` wie beim Whisper-Dienst gegen Zweitaufruf sichern. `bpe.vocab` und `hotwords.lst` liegen im Modellordner.

- [ ] **Step 1: Tests**
  - `Hotwords_ColonInTerm_Replaced`: `["a:b", " Aptean ", ""]` ergibt `["a b", "Aptean"]`.
  - `BpeVocab_SkipsBlankAndNegatesId`: `["▁the 5", "<blk> 8192"]` ergibt `["▁the\t-5"]`.
- [ ] **Step 2:** `dotnet test --filter Parakeet`, erwartet: Fehler.
- [ ] **Step 3:** Implementieren. Loggen wie beim Whisper-Dienst: Ladezeit, Dauer, Echtzeitfaktor, Anzahl Begriffe.
- [ ] **Step 4:** `dotnet test`, erwartet: grün.
- [ ] **Step 5: Handtest** im Messprogramm: Vokabular vorübergehend um `test@beispiel` und `🙂` ergänzen. Erwartet: kein Absturz. Bei Absturz solche Begriffe in `Hotwords` verwerfen und Test ergänzen.

### Task 4: Auswahl und Verdrahtung

**Files:**
- Create: `Schnack/Models/SpeechEngine.cs`, `Schnack/Services/SelectingTranscriptionService.cs`
- Modify: `Schnack/Models/AppSettings.cs`, `Schnack/App.xaml.cs`, `Schnack/Services/Internal/LivePreviewPolicy.cs`, `Schnack/Services/DictationOrchestrator.cs` (Fehlertext), Texte
- Test: `Schnack.Tests/SelectingTranscriptionServiceTests.cs`, `ServiceRegistrationTests.cs`, `LivePreviewPolicyTests.cs`, `JsonSettingsServiceTests.cs`

**Interfaces:**
- Produces:
  - `enum SpeechEngine { Whisper, Parakeet }` mit `JsonStringEnumConverter` wie `AiService`; `AppSettings.SpeechEngine`, Standard `Whisper`.
  - `SelectingTranscriptionService(ISettingsService settings, ITranscriptionService whisper, IWhisperWarmup whisperWarmup, ITranscriptionService parakeet, IWhisperWarmup parakeetWarmup) : ITranscriptionService, IWhisperWarmup`. Per DI-Fabrik aus den zwei konkreten Diensten gebaut.
- `DisposeAsync` des Auswahldienstes tut nichts: der Container entsorgt die konkreten Dienste selbst.
- Kurzes Audio: unter 0,3 s (WAV bis 44 + 9600 Bytes, bzw. unter 4800 Samples) Rückgabe `""`, ohne eine Erkennung aufzurufen.

- [ ] **Step 1: Tests**
  - `Transcribe_UsesEngineFromSettings`, inklusive Wechsel zwischen zwei Aufrufen.
  - `Transcribe_ShortAudio_ReturnsEmptyWithoutCallingEngine` (Datei und Samples).
  - `IsActive_Parakeet_NoGpuNeeded`: `LiveDictation = true, SpeechEngine = Parakeet, WhisperUseGpu = false` ergibt `true`.
  - `Load_OldFileWithoutSpeechEngine_DefaultsToWhisper`.
  - `ServiceRegistrationTests`: neue Registrierungen lösen auf, Provider-Entsorgung wirft nicht.
- [ ] **Step 2:** `dotnet test`, erwartet: die neuen Tests scheitern.
- [ ] **Step 3:** Implementieren. In `App.xaml.cs`: Start-Hinweis und `modelNowAvailable` prüfen das Modell der gewählten Erkennung; `reloadNeeded` zusätzlich bei Wechsel von `SpeechEngine` oder, mit Parakeet, des Vokabulars. `SchnackError.ParakeetModelMissing` im Orchestrator auf neue Texte legen.
- [ ] **Step 4:** `dotnet test`, erwartet: grün.

`// shortcut: nach einem Wechsel bleiben beide Modelle bis zum Beenden im Speicher; entladen, wenn das stört.`

### Task 5: Einstellungsdialog und Doku

**Files:**
- Modify: `Schnack/ViewModels/SettingsViewModel.cs`, `Schnack/Views/SettingsWindow.xaml`, Texte, `CLAUDE.md`, `README.md`, `PROJEKT_STATUS.md`, `docs/specs/2026-12-13-live-vorschau.md`

- [ ] **Step 1:** Tab „Spracherkennung“: zwei RadioButtons (Muster wie KI-Dienst) „Whisper“ und „Parakeet Ultra“. Whisper-Modell und GPU-Haken nur bei Whisper sichtbar. Bei Parakeet Status und Download-Knopf (ca. 640 MB). Vorladen und Vokabular gelten für beide. `IsDirty` und Speichern mitführen. Der GPU-Zwang des Live-Vorschau-Schalters entfällt bei Parakeet.
- [ ] **Step 2:** Hinweistext unter der Auswahl: „Parakeet erkennt die Sprache selbst. Die Diktiersprache wirkt nur auf Glättung und Übersetzung.“ (englisch sinngemäß).
- [ ] **Step 3:** Doku. `CLAUDE.md`: Tech-Stack, Wo-was-liegt, Messwerte. `README.md`: Datenschutz, Bibliotheken, Namensnennung „Parakeet Ultra (Moondream), auf Basis NVIDIA Parakeet TDT v3, CC BY 4.0“. Live-Vorschau-Spec Punkt 5: GPU nur bei Whisper.
- [ ] **Step 4:** `dotnet build` und `dotnet test`, erwartet: grün.
- [ ] **Step 5: Handtest:** Download, Wechsel ohne Neustart, Diktat mit Vokabular, Live-Vorschau ohne GPU, leere Aufnahme.
- [ ] **Step 6:** `.\build-release.ps1 -SkipUpload`, Paketgröße mit 1.6.4 vergleichen und nennen.
- [ ] **Step 7:** Version erfragen (Vorschlag: Minor). `tools/ParakeetTest` behalten oder löschen erfragen.
