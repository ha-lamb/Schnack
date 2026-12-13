using Schnack.Models;

namespace Schnack.Services.Internal;

internal static class LivePreviewPolicy
{
    /// <summary>
    /// Ohne Glättung kann niemand übersetzen — dann ist der Modus effektiv Korrektur, egal
    /// was gewählt ist. Abgeleitet aus den Settings statt aus der mutablen CurrentMode-Property.
    /// </summary>
    public static DictationMode EffectiveMode(AppSettings settings, bool smoothingActive) =>
        smoothingActive ? DictationChoice.FromSettings(settings).Mode : DictationMode.Correct;

    // Ohne Streaming-API wird wiederholt gerechnet. Whisper schafft das nur mit Vulkan schnell
    // genug, Parakeet auch auf dem Prozessor. In Übersetzungs-Modi zeigte die Vorschau die falsche Sprache.
    public static bool IsActive(AppSettings settings, bool smoothingActive) =>
        settings.LiveDictation
        && (settings.WhisperUseGpu || settings.SpeechEngine == SpeechEngine.Parakeet)
        && EffectiveMode(settings, smoothingActive) == DictationMode.Correct;
}
