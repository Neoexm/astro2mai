using System.Globalization;
using System.Runtime.CompilerServices;

namespace Astro2Mai.Core;

/// <summary>
/// Guarantees locale-proof number parsing across the whole process (MaiLib and our own
/// code call <c>double.Parse</c>/<c>int.Parse</c> without an explicit culture, so on a
/// comma-decimal locale "145.0" would otherwise be misparsed).
///
/// This replaces the previous &lt;InvariantGlobalization&gt;true&lt;/InvariantGlobalization&gt;
/// build setting, which forced the entire runtime into invariant-globalization mode and made
/// WPF crash at startup ("Cannot find non-neutral culture related to 'en-us'"). Setting the
/// invariant culture as the process default achieves the same parsing safety WITHOUT disabling
/// globalization, so WPF can still resolve en-US to a specific culture.
///
/// The module initializer runs the first time any type in Astro2Mai.Core is touched, which is
/// always before chart/metadata parsing happens.
/// </summary>
internal static class CultureBootstrap
{
    [ModuleInitializer]
    internal static void Init()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
    }
}
