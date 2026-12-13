using System.Text.Json.Serialization;

namespace Schnack.Models;

/// <summary>Lokale Spracherkennung. Beide rechnen auf diesem Rechner.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpeechEngine
{
    [JsonStringEnumMemberName("whisper")]
    Whisper,
    [JsonStringEnumMemberName("parakeet")]
    Parakeet
}
