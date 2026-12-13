namespace Schnack.Services;

/// <summary>Vorschaufenster für den Live-Text während der Aufnahme. Alle Methoden sind threadsicher.</summary>
public interface ILivePreviewUi : IDisposable
{
    void Show(nint targetHwnd);
    void SetText(string text);
    void SetSmoothing();
    void Close();
}
