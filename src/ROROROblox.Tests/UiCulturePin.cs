using System.Globalization;
using System.Runtime.CompilerServices;

namespace ROROROblox.Tests;

/// <summary>
/// The suite asserts English copy, and the app ships translations, so on a PC whose Windows is in
/// French the same code returns French and those tests fail. This pins the UI language only; number
/// and date formats stay the machine's own (see <see cref="FormatCultureProbe"/>).
/// </summary>
internal static class UiCulturePin
{
    [ModuleInitializer]
    internal static void Apply()
    {
        var english = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }
}
