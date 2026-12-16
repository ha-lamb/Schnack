# Privacy Policy / Datenschutzerklärung

*Deutsch weiter unten.*

## English

Schnack is a Windows tray tool that turns speech into text. It has no user accounts, no telemetry and no analytics. The maintainer operates no server and receives no data from the program.

**Speech recognition runs locally.** Audio is recorded from the microphone and transcribed on your own computer with Whisper (Whisper.net). Audio never leaves the device. Temporary WAV files in `%TEMP%\Schnack\` are deleted after processing.

Schnack connects to other systems only in these cases:

| No. | Connection | When | What is sent |
|---|---|---|---|
| 1 | OpenAI (`api.openai.com`) or Anthropic (`api.anthropic.com`) | Only if you enter an API key and turn on "Text glätten" (text smoothing). You choose the service. | The transcript of each dictation and your vocabulary list, together with your API key. No audio. The privacy policy of the service you chose applies: [OpenAI](https://openai.com/policies/privacy-policy), [Anthropic](https://www.anthropic.com/legal/privacy). |
| 2 | Your locally installed, signed-in `codex`, `claude` or `grok` CLI | Only if you choose "Signed-in CLI (subscription)" as access and turn on text smoothing. Grok is only available this way. | Schnack starts the CLI and passes the transcript (stdin) and the rules including your vocabulary list (a temporary file in `%TEMP%\Schnack\cli\`, deleted right after the call). The CLI sends them to its provider under your own account; its terms and plan limits apply. A Grok CLI signed in through Cursor also routes through Cursor. Schnack stores no credentials of these CLIs. |
| 3 | GitHub (`github.com/ha-lamb/Schnack`) | Update check at startup and when you click "Check for updates"; download when you install an update. | An anonymous HTTPS request. No personal data. [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). |
| 4 | Hugging Face (`huggingface.co`) | Only when you click "Download" for a speech model (Whisper or Parakeet) in the settings. | An anonymous HTTPS request for the model file. [Hugging Face privacy policy](https://huggingface.co/privacy). |

With text smoothing turned off, Schnack sends no dictation content anywhere and works offline (apart from the update check).

**Stored on your computer:** settings in `%APPDATA%\Schnack\settings.json`; API keys encrypted with Windows DPAPI in `%APPDATA%\Schnack\` and bound to your Windows account; Whisper models in `%APPDATA%\Schnack\models\`; log files in `%APPDATA%\Schnack\logs\`. Logs contain no transcripts, no audio and no API keys.

**Uninstall:** Windows Settings → Apps → Schnack → Uninstall. To remove settings, keys and models as well, delete `%APPDATA%\Schnack\`.

## Deutsch

Schnack ist ein Windows-Tray-Werkzeug, das Sprache in Text umwandelt. Es gibt keine Benutzerkonten, keine Telemetrie und keine Nutzungsanalyse. Der Maintainer betreibt keinen Server und erhält keine Daten aus dem Programm.

**Die Spracherkennung läuft lokal.** Die Aufnahme wird auf deinem Rechner mit Whisper (Whisper.net) erkannt. Audio verlässt das Gerät nie. Temporäre WAV-Dateien in `%TEMP%\Schnack\` werden nach der Verarbeitung gelöscht.

Schnack verbindet sich nur in diesen Fällen mit anderen Systemen:

| Nr. | Verbindung | Wann | Was übertragen wird |
|---|---|---|---|
| 1 | OpenAI (`api.openai.com`) oder Anthropic (`api.anthropic.com`) | Nur wenn du einen API-Schlüssel hinterlegst und „Text glätten“ einschaltest. Den Dienst wählst du selbst. | Das Transkript jedes Diktats und deine Vokabelliste, zusammen mit deinem Schlüssel. Kein Audio. Es gilt die Datenschutzerklärung des gewählten Dienstes: [OpenAI](https://openai.com/policies/privacy-policy), [Anthropic](https://www.anthropic.com/legal/privacy). |
| 2 | Deine lokal installierte, angemeldete `codex`-, `claude`- oder `grok`-CLI | Nur wenn du als Zugang „Angemeldete CLI (Abo)“ wählst und die Glättung einschaltest. Grok gibt es nur so. | Schnack startet die CLI und übergibt das Transkript (stdin) und die Regeln samt Vokabelliste (temporäre Datei in `%TEMP%\Schnack\cli\`, direkt nach dem Aufruf gelöscht). Die CLI sendet sie unter deinem eigenen Konto an ihren Anbieter; es gelten dessen Bedingungen und Abo-Limits. Eine über Cursor angemeldete Grok-CLI läuft zusätzlich über Cursor. Schnack speichert keine Anmeldedaten dieser CLIs. |
| 3 | GitHub (`github.com/ha-lamb/Schnack`) | Update-Prüfung beim Start und auf Klick; Download beim Installieren eines Updates. | Eine anonyme HTTPS-Anfrage, keine persönlichen Daten. |
| 4 | Hugging Face (`huggingface.co`) | Nur wenn du in den Einstellungen ein Sprachmodell (Whisper oder Parakeet) herunterlädst. | Eine anonyme HTTPS-Anfrage nach der Modelldatei. |

Mit ausgeschalteter Glättung sendet Schnack keine Diktatinhalte und arbeitet offline, abgesehen von der Update-Prüfung.

**Auf deinem Rechner gespeichert:** Einstellungen in `%APPDATA%\Schnack\settings.json`; API-Schlüssel per Windows-DPAPI verschlüsselt in `%APPDATA%\Schnack\`, an dein Windows-Konto gebunden; Whisper-Modelle in `%APPDATA%\Schnack\models\`; Logs in `%APPDATA%\Schnack\logs\`. Logs enthalten keine Transkripte, kein Audio und keine Schlüssel.

**Deinstallieren:** Windows-Einstellungen → Apps → Schnack → Deinstallieren. Um auch Einstellungen, Schlüssel und Modelle zu entfernen, `%APPDATA%\Schnack\` löschen.
