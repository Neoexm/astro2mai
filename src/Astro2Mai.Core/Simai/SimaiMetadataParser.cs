using System.Globalization;
using System.Text;
using Astro2Mai.Core.Model;

namespace Astro2Mai.Core.Simai;

/// <summary>
/// Parses the header and difficulty metadata of a simai <c>maidata.txt</c>.
/// This does NOT parse note bodies (that is the chart backend's job) — it only
/// extracts &amp;key=value fields and detects which difficulties carry chart data.
/// </summary>
public static class SimaiMetadataParser
{
    /// <summary>
    /// simai difficulty index (from &amp;inote_N) → maimai slot.
    /// AstroDX convention: 1=Easy, 2=Basic, 3=Advanced, 4=Expert, 5=Master, 6=Re:Master, 7=Utage.
    /// Easy (1) has no DX slot. Rule: slot = index − 2.
    /// </summary>
    public static MaimaiDifficulty? SlotForSimaiIndex(int index) => index switch
    {
        2 => MaimaiDifficulty.Basic,
        3 => MaimaiDifficulty.Advanced,
        4 => MaimaiDifficulty.Expert,
        5 => MaimaiDifficulty.Master,
        6 => MaimaiDifficulty.ReMaster,
        7 => MaimaiDifficulty.Utage,
        _ => null, // 1 (Easy) or out of range
    };

    private static bool HasRealChart(IReadOnlyDictionary<string, string> fields, int index)
        => fields.TryGetValue($"inote_{index}", out var v) && v.Trim().Length > 0 && v.Trim() != "E";

    public static SimaiMetadata Parse(string maidataText)
    {
        var fields = SplitFields(maidataText);

        string Get(string key) => fields.TryGetValue(key, out var v) ? v.Trim() : "";

        var meta = new SimaiMetadata
        {
            Title = Get("title"),
            Artist = Get("artist"),
            Designer = Get("des"),
            ShortId = Get("shortid"),
            Genre = Get("genre"),
            Cabinet = Get("cabinet"),
            SourceVersion = Get("version"),
            WholeBpm = ParseDouble(Get("wholebpm")),
            FirstOffsetSeconds = ParseDouble(Get("first")),
            ChartConverter = Get("chartconverter"),
            RawFields = fields,
        };

        // maimai has no "Easy" difficulty (simai index 1). If a chart lives only in slot 1 and Basic
        // (index 2) is empty, promote it to Basic so a single-difficulty (or joke) chart authored in the
        // first slot isn't silently dropped. If both 1 and 2 have charts, index 1 has nowhere to go and
        // is left slot-less (rare).
        bool promoteEasyToBasic = HasRealChart(fields, 1) && !HasRealChart(fields, 2);

        for (int n = 1; n <= 7; n++)
        {
            bool hasInote = fields.TryGetValue($"inote_{n}", out var inote);
            bool hasLevel = fields.TryGetValue($"lv_{n}", out var lv);
            if (!hasInote && !hasLevel) continue;

            string body = (inote ?? "").Trim();
            // Treat a lone "E" (simai end marker) or empty as no chart.
            bool hasChart = body.Length > 0 && body.Trim() != "E";

            var slot = SlotForSimaiIndex(n);
            if (n == 1 && hasChart && promoteEasyToBasic) slot = MaimaiDifficulty.Basic;

            string designer = fields.TryGetValue($"des_{n}", out var d) && d.Trim().Length > 0
                ? d.Trim()
                : meta.Designer;
            if (designer == "-") designer = meta.Designer; // "-" is a common placeholder

            var (level, dec, text) = ParseLevel(lv ?? "");

            meta.Difficulties.Add(new SimaiDifficulty
            {
                SimaiIndex = n,
                Slot = slot,
                LevelText = text,
                Level = level,
                LevelDecimal = dec,
                Designer = designer,
                HasChart = hasChart,
                InoteRaw = inote ?? "",
            });
        }

        return meta;
    }

    /// <summary>
    /// Splits a maidata file into &amp;key=value pairs. Values run until the next line
    /// that begins with '&amp;' (so multi-line inote blocks are captured whole).
    /// </summary>
    internal static Dictionary<string, string> SplitFields(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Normalize newlines.
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');

        string? key = null;
        var value = new StringBuilder();

        void Flush()
        {
            if (key is not null)
                result[key] = value.ToString().TrimEnd('\n');
            value.Clear();
        }

        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("&"))
            {
                Flush();
                int eq = line.IndexOf('=');
                if (eq < 0) { key = line[1..].Trim(); value.Clear(); continue; }
                key = line[1..eq].Trim();
                value.Clear();
                value.Append(line[(eq + 1)..]);
            }
            else if (key is not null)
            {
                value.Append('\n');
                value.Append(line);
            }
        }
        Flush();
        return result;
    }

    /// <summary>Parses "12+", "10", "13.7", "7" → (major, decimal 0..9, normalized text).</summary>
    public static (int level, int dec, string text) ParseLevel(string raw)
    {
        raw = raw.Trim();
        if (raw.Length == 0) return (0, 0, "");

        if (raw.EndsWith("+"))
        {
            int major = ParseInt(raw[..^1]);
            return (major, 7, raw); // "+" tier => decimal >= 7 displays as "+"
        }
        if (raw.Contains('.'))
        {
            var parts = raw.Split('.', 2);
            int major = ParseInt(parts[0]);
            int dec = 0;
            if (parts[1].Length > 0 && int.TryParse(parts[1].AsSpan(0, 1), out var dd)) dec = dd;
            return (major, dec, raw);
        }
        return (ParseInt(raw), 0, raw);
    }

    private static int ParseInt(string s)
        => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static double ParseDouble(string s)
        => double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0;
}
