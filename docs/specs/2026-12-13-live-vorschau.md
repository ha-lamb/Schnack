# Spezifikation: Live-Vorschau

Stand: 13.12.2026, aufgenommen im Grilling mit Hauke.

## Anlass

Bei Handy (github.com/cjpais/Handy) sieht man den gesprochenen Text schon während der Aufnahme. Handy tippt ihn dabei nicht ins Zielfeld, sondern zeigt ihn in einem eigenen Fenster und fügt am Ende einmal ein. Live-Text gibt es bei Handy nur mit Streaming-Modellen, nicht mit Whisper.

Whisper.net 1.9.0 hat keine Streaming-API. Schnack rechnet deshalb die bisherige Aufnahme in Abständen neu.

## Festlegungen

| Nr. | Punkt | Festlegung |
|---|---|---|
| 1 | Umfang | Ausschluss „Live-Vorschau“ in `CLAUDE.md` aufheben, mit Begründung |
| 2 | Anzeige | Eigenes Vorschaufenster. Eingefügt wird einmal am Ende, wie bisher |
| 3 | Schalter | Nur in den Einstellungen, Standard aus |
| 4 | Übersetzungs-Modi | Keine Vorschau, normaler Ablauf |
| 5 | Voraussetzung | Mit Whisper nur mit GPU (Vulkan), sonst Schalter ausgegraut. Mit Parakeet auch auf CPU |
| 6 | Takt | Alle 1,5 s ein Lauf über die ganze bisherige Aufnahme. Nie zwei gleichzeitig: Läuft einer noch, startet der nächste direkt nach dessen Ende |
| 7 | Lange Diktate | Immer die ganze Aufnahme. Die Vorschau aktualisiert dann seltener |
| 8 | Endtext | Frischer Lauf über die komplette WAV-Datei. Der Live-Stand wird verworfen |
| 9 | Position | Unten mittig über der Taskleiste, auf dem Monitor des Zielfensters. Ist keins bekannt, auf dem Hauptmonitor |
| 10 | Größe | 40 % der Monitorbreite, höchstens 800 DIP. Feste Höhe für 3 Zeilen |
| 11 | Inhalt | Neueste Wörter unten, Älteres scrollt nach oben weg |
| 12 | Verhalten | Nimmt keinen Fokus, Klicks gehen durch |
| 13 | Aussehen | Wie der schwebende Button: weiß, leicht durchscheinend, abgerundet. Oben links klein das Schnack-Symbol, darunter der Statuspunkt: rot bei Aufnahme, gelb bei Glättung |
| 14 | Nach dem Stopp | Mit Glättung zeigt es „Wird geglättet…“ und schließt beim Einfügen. Ohne Glättung schließt es direkt beim Einfügen |
| 15 | Filter | Dasselbe Vokabular und derselbe Floskel-Filter (0,80) wie beim Endtext |
| 16 | Fehler | Scheitert ein Live-Lauf, bleibt der letzte Stand stehen; ins Log nur der Ausnahmetyp. Ohne erkannte Sprache die bisherige Meldung. Bei Abbruch schließt das Fenster sofort |
| 17 | Datenschutz | Live-Text nie ins Log, nie gespeichert |
