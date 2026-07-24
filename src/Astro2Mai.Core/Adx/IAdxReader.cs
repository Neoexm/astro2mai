using Astro2Mai.Core.Model;

namespace Astro2Mai.Core.Adx;

/// <summary>Opens and extracts an AstroDX package so downstream stages can read its contents.</summary>
public interface IAdxReader
{
    /// <summary>
    /// Opens <paramref name="adxPath"/>, extracts it into a temp working directory, and returns
    /// the discovered structure. The caller owns <see cref="AdxPackage.WorkingDirectory"/> and
    /// should delete it when done (unless keeping it for debugging).
    /// </summary>
    AdxPackage Read(string adxPath);
}
