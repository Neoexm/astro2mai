using System.Text;

namespace Astro2Mai.Core.Charts;

/// <summary>
/// Cleans maidata text before handing it to MaiLib, working around known MaiLib quirks:
/// simai <c>||</c> line comments (MaiLib issue #44) and the broken <c>inote_1</c> (Easy) branch.
/// </summary>
public static class SimaiPreprocessor
{
    public static string Clean(string maidata, List<string>? warnings = null)
    {
        maidata = maidata.Replace("\r\n", "\n").Replace('\r', '\n');

        var sb = new StringBuilder(maidata.Length);
        bool strippedComment = false;

        // NOTE: &inote_1 is kept. MaiLib's SimaiTokenizer now has an explicit inote_1 → candidate "1"
        // case (previously it fell into the generic "inote_" bucket), and the metadata parser promotes a
        // lone index-1 chart to the Basic slot — so a chart authored in slot 1 is converted, not dropped.
        foreach (var raw in maidata.Split('\n'))
        {
            string line = raw;

            // Strip simai line comments ("|| ... " to end of line).
            int c = line.IndexOf("||", StringComparison.Ordinal);
            if (c >= 0) { line = line[..c]; strippedComment = true; }

            sb.Append(line).Append('\n');
        }

        if (warnings is not null && strippedComment)
            warnings.Add("Stripped simai '||' comments before conversion.");
        return sb.ToString();
    }
}
