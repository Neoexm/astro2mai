using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Astro2Mai.Core.Metadata.Serialize;

// Serialization model mirroring maimai DX (SDEZ 1.66) Music.xml exactly. The game (de)serializes
// these with XmlSerializer, so this reproduces the on-disk format and can also read existing files
// (used for ID scanning). Element order matches the real files.

[XmlRoot("MusicData")]
public sealed class MusicData
{
    [XmlElement("dataName")] public string dataName = "";
    [XmlElement("netOpenName")] public IdStr netOpenName = new();
    [XmlElement("releaseTagName")] public IdStr releaseTagName = new();
    [XmlElement("disable")] public bool disable;
    [XmlElement("longMusic")] public int longMusic;
    [XmlElement("name")] public IdStr name = new();
    [XmlElement("rightsInfoName")] public IdStr rightsInfoName = new();
    [XmlElement("sortName")] public string sortName = "";
    [XmlElement("artistName")] public IdStr artistName = new();
    [XmlElement("genreName")] public IdStr genreName = new();
    [XmlElement("bpm")] public int bpm;
    [XmlElement("version")] public int version;
    [XmlElement("AddVersion")] public IdStr AddVersion = new();
    [XmlElement("movieName")] public IdStr movieName = new();
    [XmlElement("cueName")] public IdStr cueName = new();
    [XmlElement("dresscode")] public bool dresscode;
    [XmlElement("eventName")] public IdStr eventName = new();
    [XmlElement("eventName2")] public IdStr eventName2 = new();
    [XmlElement("subEventName")] public IdStr subEventName = new();
    [XmlElement("lockType")] public int lockType;
    [XmlElement("subLockType")] public int subLockType;
    [XmlElement("dotNetListView")] public bool dotNetListView = true;

    [XmlArray("notesData")]
    [XmlArrayItem("Notes")]
    public List<Notes> notesData = new();

    [XmlElement("utageKanjiName")] public string utageKanjiName = "";
    [XmlElement("comment")] public string comment = "";
    [XmlElement("utagePlayStyle")] public int utagePlayStyle;

    [XmlArray("fixedOptions")]
    [XmlArrayItem("FixedOption")]
    public List<FixedOption> fixedOptions = new();

    [XmlElement("jacketFile")] public string jacketFile = "";
    [XmlElement("thumbnailName")] public string thumbnailName = "";
    [XmlElement("rightFile")] public string rightFile = "";
    [XmlElement("priority")] public int priority;
}

public sealed class IdStr
{
    [XmlElement("id")] public int id;
    [XmlElement("str")] public string str = "";
    public IdStr() { }
    public IdStr(int id, string str) { this.id = id; this.str = str; }
}

public sealed class Notes
{
    [XmlElement("file")] public NotesFile file = new();
    [XmlElement("level")] public int level;
    [XmlElement("levelDecimal")] public int levelDecimal;
    [XmlElement("notesDesigner")] public IdStr notesDesigner = new();
    [XmlElement("notesType")] public int notesType;
    [XmlElement("musicLevelID")] public int musicLevelID;
    [XmlElement("maxNotes")] public int maxNotes;
    [XmlElement("isEnable")] public bool isEnable;
}

public sealed class NotesFile
{
    [XmlElement("path")] public string path = "";
}

public sealed class FixedOption
{
    [XmlElement("_fixedOptionName")] public string _fixedOptionName = "";
    [XmlElement("_fixedOptionValue")] public string _fixedOptionValue = "";
    public static FixedOption None() => new() { _fixedOptionName = "None", _fixedOptionValue = "None" };
}

/// <summary>Serialize/deserialize Music.xml in the game's exact format (UTF-8, xsi/xsd namespaces).</summary>
public static class MusicXml
{
    private static readonly XmlSerializer Serializer = new(typeof(MusicData));

    public static string Serialize(MusicData data)
    {
        var settings = new XmlWriterSettings
        {
            Indent = true,
            IndentChars = "  ",
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
        };
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            // Default namespaces (xsi/xsd) exactly as the game writes them.
            var ns = new XmlSerializerNamespaces();
            ns.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
            ns.Add("xsd", "http://www.w3.org/2001/XMLSchema");
            Serializer.Serialize(writer, data, ns);
        }
        // XmlWriter emits `encoding="utf-8"`; ensure LF-free BOM and return text.
        return new UTF8Encoding(false).GetString(ms.ToArray());
    }

    public static MusicData Deserialize(string xml)
    {
        using var reader = new StringReader(xml);
        return (MusicData)Serializer.Deserialize(reader)!;
    }

    /// <summary>Reads only the song id (name.id) from a Music.xml, tolerating malformed files.</summary>
    public static int? TryReadId(string xml)
    {
        try { return Deserialize(xml).name.id; }
        catch { return null; }
    }
}
