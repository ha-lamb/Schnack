using System.IO;
using System.Windows;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class ClipboardTextTests
{
    [Fact]
    public void Create_CarriesTextAndHistoryExclusionFlags()
    {
        var data = ClipboardText.Create("Grüße");

        Assert.Equal("Grüße", data.GetText(TextDataFormat.UnicodeText));
        foreach (var format in new[]
        {
            "ExcludeClipboardContentFromMonitorProcessing",
            "CanIncludeInClipboardHistory",
            "CanUploadToCloudClipboard",
        })
        {
            // Windows liest ein DWORD; 0 heißt "nein".
            var stream = Assert.IsType<MemoryStream>(data.GetData(format));
            Assert.Equal(new byte[4], stream.ToArray());
        }
    }
}
