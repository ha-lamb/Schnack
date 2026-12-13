using System.IO;
using System.Windows;

namespace Schnack.Services.Internal;

/// <summary>Einziger Schreibweg in die Zwischenablage: ohne Win+V-Verlauf und Cloud-Sync.</summary>
internal static class ClipboardText
{
    // Von Windows ausgewertete Formate; jeweils ein DWORD 0.
    private static readonly string[] ExclusionFormats =
    [
        "ExcludeClipboardContentFromMonitorProcessing",
        "CanIncludeInClipboardHistory",
        "CanUploadToCloudClipboard",
    ];

    public static DataObject Create(string text)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        foreach (var format in ExclusionFormats)
            data.SetData(format, new MemoryStream(new byte[4]));
        return data;
    }

    // copy: true — der Inhalt bleibt auch nach Programmende erhalten.
    public static void Set(string text) => Clipboard.SetDataObject(Create(text), copy: true);
}
