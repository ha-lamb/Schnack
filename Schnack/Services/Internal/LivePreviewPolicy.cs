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

    // Nur mit GPU: ohne Streaming-API rechnet Whisper wiederholt, und das schafft nur Vulkan
    // schnell genug. In Übersetzungs-Modi zeigte die Vorschau die falsche Sprache.
    public static bool IsActive(AppSettings settings, bool smoothingActive) =>
        settings.LiveDictation
        && settings.WhisperUseGpu
        && EffectiveMode(settings, smoothingActive) == DictationMode.Correct;
}
