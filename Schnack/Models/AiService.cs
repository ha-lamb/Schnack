using System.Text.Json.Serialization;

namespace Schnack.Models;

/// <summary>
/// Der KI-Dienst, der die Nachbearbeitung übernimmt — Glätten und Übersetzen.
/// Die Spracherkennung ist davon unberührt: sie läuft immer lokal über Whisper.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiService
{
    [JsonStringEnumMemberName("openai")]
    OpenAi,
    [JsonStringEnumMemberName("claude")]
    Claude,
    /// <summary>Nur über die lokal angemeldete Grok-CLI — einen xAI-API-Weg gibt es (noch) nicht.</summary>
    [JsonStringEnumMemberName("grok")]
    Grok
}
