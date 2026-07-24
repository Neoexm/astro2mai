using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Astro2Mai.Core.Metadata.Serialize;

// MusicVersion.xml model (SDEZ 1.66 format). The game buckets the music-select VERSION filter by
// Music.xml's <AddVersion><id>, and renders each tab from the matching MusicVersionData (genreNameTwoLine
// text, Color, and FileName sprite). Version tabs are ordered by ascending AddVersion id, so a new id
// greater than every official one sorts last (newest).
[XmlRoot("MusicVersionData")]
public sealed class MusicVersionData
{
    [XmlElement("dataName")] public string dataName = "";
    [XmlElement("name")] public IdStr name = new();
    [XmlElement("genreName")] public string genreName = "";
    [XmlElement("genreNameTwoLine")] public string genreNameTwoLine = "";
    [XmlElement("version")] public int version;
    [XmlElement("Color")] public ColorRgb Color = new();
    [XmlElement("FileName")] public string FileName = "";
    [XmlElement("priority")] public int priority;
    [XmlElement("disable")] public bool disable;
}

public static class VersionXml
{
    private static readonly XmlSerializer Ser = new(typeof(MusicVersionData));

    private static XmlSerializerNamespaces StdNs()
    {
        var ns = new XmlSerializerNamespaces();
        ns.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
        ns.Add("xsd", "http://www.w3.org/2001/XMLSchema");
        return ns;
    }

    private static XmlWriterSettings Settings() => new()
    {
        Indent = true,
        IndentChars = "  ",
        Encoding = new UTF8Encoding(false),
        OmitXmlDeclaration = false,
    };

    public static string Serialize(MusicVersionData d)
    {
        using var ms = new MemoryStream();
        using (var w = XmlWriter.Create(ms, Settings()))
            Ser.Serialize(w, d, StdNs());
        return new UTF8Encoding(false).GetString(ms.ToArray());
    }
}
