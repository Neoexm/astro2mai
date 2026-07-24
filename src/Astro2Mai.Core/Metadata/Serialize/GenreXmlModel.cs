using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Astro2Mai.Core.Metadata.Serialize;

// MusicGenre.xml and MusicGenreSort.xml models (SDEZ 1.66 format).

[XmlRoot("MusicGenreData")]
public sealed class MusicGenreData
{
    [XmlElement("dataName")] public string dataName = "";
    [XmlElement("name")] public IdStr name = new();
    [XmlElement("genreName")] public string genreName = "";
    [XmlElement("genreNameTwoLine")] public string genreNameTwoLine = "";
    [XmlElement("Color")] public ColorRgb Color = new();
    [XmlElement("FileName")] public string FileName = "";
    [XmlElement("priority")] public int priority;
    [XmlElement("disable")] public bool disable;
}

public sealed class ColorRgb
{
    [XmlElement("R")] public int R;
    [XmlElement("G")] public int G;
    [XmlElement("B")] public int B;
    public ColorRgb() { }
    public ColorRgb(int r, int g, int b) { R = r; G = g; B = b; }
}

public sealed class StringID
{
    [XmlElement("id")] public int id;
    [XmlElement("str")] public string str = "";
    public StringID() { }
    public StringID(int id, string str) { this.id = id; this.str = str; }
}

[XmlRoot("SerializeSortData")]
public sealed class SerializeSortData
{
    [XmlElement("dataName")] public string dataName = "";
    [XmlArray("SortList")]
    [XmlArrayItem("StringID")]
    public List<StringID> SortList = new();
}

public static class GenreXml
{
    private static readonly XmlSerializer GenreSer = new(typeof(MusicGenreData));
    private static readonly XmlSerializer SortSer = new(typeof(SerializeSortData));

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

    public static string SerializeGenre(MusicGenreData d) => Write(GenreSer, d);
    public static string SerializeSort(SerializeSortData d) => Write(SortSer, d);

    public static SerializeSortData DeserializeSort(string xml)
    {
        using var r = new StringReader(xml);
        return (SerializeSortData)SortSer.Deserialize(r)!;
    }

    private static string Write(XmlSerializer ser, object o)
    {
        using var ms = new MemoryStream();
        using (var w = XmlWriter.Create(ms, Settings()))
            ser.Serialize(w, o, StdNs());
        return new UTF8Encoding(false).GetString(ms.ToArray());
    }
}
