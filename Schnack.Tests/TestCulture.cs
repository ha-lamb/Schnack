using System.Globalization;
using System.Runtime.CompilerServices;

namespace Schnack.Tests;

// Die Tests prüfen deutsche Meldungstexte. Ohne feste Sprache scheitern sie auf
// Rechnern mit englischem Windows, etwa dem GitHub-Runner.
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Init()
    {
        var de = new CultureInfo("de");
        CultureInfo.DefaultThreadCurrentUICulture = de;
        CultureInfo.CurrentUICulture = de;
    }
}
