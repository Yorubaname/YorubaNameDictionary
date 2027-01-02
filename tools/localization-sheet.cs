#:package ClosedXML@0.105.1
#:property PublishAot=false

// YorubaWord translation workbook: export the website's text for translators and import their work.
//
// Run from the repository root (--file is needed: the root also holds docker-compose.dcproj):
//   dotnet run --file tools/localization-sheet.cs -- export [--resources <dir>] [--out <file>]
//   dotnet run --file tools/localization-sheet.cs -- import <file> [--resources <dir>] [--check]
//   dotnet run --file tools/localization-sheet.cs -- verify [--resources <dir>]
//   dotnet run --file tools/localization-sheet.cs -- audit [paths...]
//   dotnet run --file tools/localization-sheet.cs -- selftest
//
// Exit codes: 0 = ok, 1 = findings or rejected rows, 2 = usage error.

using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ClosedXML.Excel;

return Cli.Run(args);

static class Cli
{
    public const string DefaultResources = "Words.Website/Resources";
    public const string DefaultPages = "Words.Website/Pages";

    public static int Run(string[] args)
    {
        if (args.Length == 0) return Usage();
        try
        {
            return args[0] switch
            {
                "export" => Commands.Export(Opt(args, "--resources") ?? DefaultResources, Opt(args, "--out")),
                "import" when args.Length > 1 => Commands.Import(args[1], Opt(args, "--resources") ?? DefaultResources, args.Contains("--check")),
                "verify" => Commands.Verify(Opt(args, "--resources") ?? DefaultResources),
                "audit" => Commands.Audit(args.Skip(1).ToArray()),
                "selftest" => SelfTest.Run(),
                _ => Usage(),
            };
        }
        catch (UsageException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    static string? Opt(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static int Usage()
    {
        Console.Error.WriteLine("usage: export [--resources <dir>] [--out <file>] | import <file> [--resources <dir>] [--check] | verify [--resources <dir>] | audit [paths...] | selftest");
        return 2;
    }
}

sealed class UsageException(string message) : Exception(message);

record Entry(string Key, string? Value, string? Comment, bool NullRef);

// One .resx file, edited in place so a diff shows only the values that changed.
sealed class ResxFile
{
    readonly string path;
    readonly string prolog;
    readonly bool bom, crlf;
    readonly XDocument doc;

    ResxFile(string path)
    {
        this.path = path;
        var bytes = File.ReadAllBytes(path);
        bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        crlf = text.Contains("\r\n");
        var rootAt = text.IndexOf("<root", StringComparison.Ordinal);
        prolog = rootAt > 0 ? text[..rootAt] : "";
        doc = XDocument.Parse(text, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    public static ResxFile Load(string dir, string name)
    {
        var p = Path.Combine(dir, name);
        if (!File.Exists(p)) throw new UsageException($"not found: {p}");
        return new ResxFile(p);
    }

    IEnumerable<XElement> Data => doc.Root!.Elements("data");

    public List<Entry> Entries => Data.Select(d => new Entry(
        (string?)d.Attribute("name") ?? "",
        d.Element("value")?.Value,
        d.Element("comment")?.Value,
        ((string?)d.Attribute("type") ?? "").Contains("ResXNullRef"))).ToList();

    public void Set(string key, string value)
    {
        var d = Data.First(x => (string?)x.Attribute("name") == key);
        d.Attribute("type")?.Remove();
        if (d.Attribute(XNamespace.Xml + "space") is null) d.SetAttributeValue(XNamespace.Xml + "space", "preserve");
        var v = d.Element("value");
        if (v is null) d.AddFirst(v = new XElement("value"));
        v.Value = value;
    }

    public void Save()
    {
        var text = prolog + doc.Root!.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        text = text.Replace("\r\n", "\n");
        if (crlf) text = text.Replace("\n", "\r\n");
        File.WriteAllBytes(path, new UTF8Encoding(bom).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(text)).ToArray());
    }
}

static class Commands
{
    const string EnFile = "Messages.resx", YoFile = "Messages.yo.resx", Site = "https://www.yorubaword.com";

    static readonly string[] Columns =
        ["Key", "Page", "Where on the page", "Link", "English", "Current Yorùbá", "Suggested Yorùbá", "New Yorùbá translation", "Notes for the developer"];

    const string SuggestionMarker = " Suggested Yorùbá: ";

    // A key's comment may end with "Suggested Yorùbá: …"; that part gets its own column.
    static (string Where, string Suggestion) SplitComment(string? comment)
    {
        var c = (comment ?? "").Normalize(NormalizationForm.FormC);
        var i = c.IndexOf(SuggestionMarker, StringComparison.Ordinal);
        return i < 0 ? (c, "") : (c[..i].TrimEnd(), c[(i + SuggestionMarker.Length)..].Trim());
    }

    // Where each key's text appears: by prefix for new keys, by name for the older un-prefixed ones.
    static readonly Dictionary<string, (string Page, string? Path)> Prefixes = new()
    {
        ["layout"] = ("Every page", "/"),
        ["home"] = ("Home", "/"),
        ["about"] = ("About", "/about-us"),
        ["contact"] = ("Contact", "/contact-us"),
        ["faq"] = ("FAQ", "/faqs"),
        ["alphabet"] = ("Words by letter", "/alphabet/a"),
        ["search"] = ("Search results", null),
        ["entry"] = ("Any word page", null),
        ["submit"] = ("Submit a word", "/submit-word"),
        ["terms"] = ("Terms of Use", "/terms"),
        ["js"] = ("Pop-up messages and buttons", null),
    };

    static readonly Dictionary<string, string> Legacy = new()
    {
        ["home"] = "layout", ["about"] = "layout", ["faqs"] = "layout", ["contact"] = "layout",
        ["about-us"] = "layout", ["newsletter"] = "layout", ["stay-updated"] = "layout", ["enter-email"] = "layout",
        ["follow-us"] = "layout", ["we-are-social"] = "layout", ["terms-of-use"] = "layout", ["search-plchol"] = "layout",
        ["word-count-tagline"] = "layout",
        ["latest-search"] = "home", ["latest-add"] = "home", ["most-popular"] = "home",
        ["would-you-like-to-add"] = "home", ["appreciate-input"] = "home", ["add-to-dictionary"] = "home",
        ["topDefinition"] = "search", ["english-translation"] = "search",
        ["entry-not-found-no-match"] = "search", ["entry-not-found-suggest-pretext"] = "search",
        ["entry-not-found-similar-names"] = "search", ["go-to-suggest-linktext"] = "search",
        ["words-starting-with"] = "alphabet",
        ["entry-not-found-minikeyb-text"] = "submit",
    };

    static (string Page, string? Link) Where(string key)
    {
        var area = Legacy.TryGetValue(key, out var a) ? a : key.Split('.')[0];
        if (key.StartsWith("submitname-", StringComparison.Ordinal)) area = "submit";
        return Prefixes.TryGetValue(area, out var w) ? (w.Page, w.Path is null ? null : Site + w.Path) : ("Other", null);
    }

    static readonly string[] Instructions =
    [
        "How to fill in this sheet",
        "",
        "1. Open the Translations tab. Each row is one piece of text from YorubaWord.com.",
        "2. Columns A to F tell you which text it is, where it appears on the site, the English, and any Yorùbá the site already shows. Please don't change, delete or move these columns or any rows.",
        "3. Write your Yorùbá in the column \"New Yorùbá translation\". If you're happy with the text the site already shows, leave that box empty. Empty boxes are skipped.",
        "4. A few rows have a \"Suggested Yorùbá\". Use it, change it, or ignore it. It is only used if you write it in \"New Yorùbá translation\".",
        "5. Some texts contain {0}, {1} and so on. The website replaces each one with a word, a date, a number or a link. Keep each one exactly as written, and move it to wherever the sentence needs it.\n\nFor example: \n- the English \"Definition of {0}\" shows on the site as \"Definition of ààfin\"; \n- in Yorùbá, \"Ìtumọ̀ {0}\" would show as \"Ìtumọ̀ ààfin\".\n\nDon't type any other curly brackets { }.",
        "6. If something is unclear, write a note in \"Notes for the developer\".",
        "7. You don't need to download or send anything. Work in this sheet, a bit at a time if you like. Whenever a batch is ready, add a comment on the task and tag me, so I can put it on the website.",
        "8. The Terms of Use page is not included yet.",
    ];

    public static int Export(string resources, string? output)
    {
        var en = ResxFile.Load(resources, EnFile).Entries;
        var yo = ResxFile.Load(resources, YoFile).Entries.ToDictionary(e => e.Key, e => e.Value);
        output ??= $"YorubaWord-translations-{DateTime.Now:yyyy-MM-dd}.xlsx";

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Translations");
        for (var c = 0; c < Columns.Length; c++) ws.Cell(1, c + 1).Value = Columns[c];
        ws.Row(1).Style.Font.Bold = true;

        var row = 2;
        foreach (var e in en.OrderBy(e => Where(e.Key).Page == "Every page" ? "" : Where(e.Key).Page, StringComparer.Ordinal))
        {
            var (page, link) = Where(e.Key);
            var current = yo.TryGetValue(e.Key, out var y) && y is not null && y != e.Value ? y : "";
            ws.Cell(row, 1).Value = e.Key;
            ws.Cell(row, 2).Value = page;
            var (where, suggestion) = SplitComment(e.Comment);
            ws.Cell(row, 3).Value = where;
            if (link is not null) { ws.Cell(row, 4).Value = link; ws.Cell(row, 4).SetHyperlink(new XLHyperlink(link)); }
            ws.Cell(row, 5).Value = e.Value ?? "";
            ws.Cell(row, 6).Value = current;
            ws.Cell(row, 7).Value = suggestion;
            row++;
        }

        ws.SheetView.FreezeRows(1);
        double[] widths = [26, 16, 40, 30, 50, 50, 40, 50, 30];
        for (var c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
        ws.Range(1, 1, Math.Max(row - 1, 1), Columns.Length).Style.Alignment.WrapText = true;
        ws.Range(1, 1, Math.Max(row - 1, 1), Columns.Length).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        if (row > 2) ws.Range(2, 8, row - 1, 9).Style.Protection.Locked = false;
        ws.Protect();

        var info = wb.AddWorksheet("Instructions");
        for (var i = 0; i < Instructions.Length; i++) info.Cell(i + 1, 1).Value = Instructions[i];
        info.Cell(1, 1).Style.Font.Bold = true;
        info.Column(1).Width = 110;
        info.Column(1).Style.Alignment.WrapText = true;

        wb.SaveAs(output);
        Console.WriteLine($"exported {row - 2} rows to {output}");
        return 0;
    }

    static readonly Regex Placeholder = new(@"\{\d+\}", RegexOptions.Compiled);

    // Any { or } left once the {n} placeholders are removed makes string.Format throw.
    static bool HasStrayBrace(string s) => Placeholder.Replace(s, "").IndexOfAny(['{', '}']) >= 0;

    static string Placeholders(string? s) =>
        string.Join(",", Placeholder.Matches(s ?? "").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    public static int Import(string workbook, string resources, bool checkOnly)
    {
        if (!File.Exists(workbook)) throw new UsageException($"not found: {workbook}");
        var english = ResxFile.Load(resources, EnFile).Entries.ToDictionary(e => e.Key, e => e.Value);
        var yoFile = ResxFile.Load(resources, YoFile);
        var yo = yoFile.Entries.ToDictionary(e => e.Key, e => e);

        using var wb = new XLWorkbook(workbook);
        if (!wb.TryGetWorksheet("Translations", out var ws)) throw new UsageException("the workbook has no Translations sheet");
        var header = ws.Row(1).CellsUsed().ToDictionary(c => c.GetString().Trim().Normalize(NormalizationForm.FormC), c => c.Address.ColumnNumber);
        if (!header.TryGetValue("Key", out var keyCol) || !header.TryGetValue("New Yorùbá translation", out var newCol))
            throw new UsageException("the Translations sheet needs the columns Key and New Yorùbá translation");
        header.TryGetValue("Notes for the developer", out var noteCol);

        int updated = 0, unchanged = 0;
        var rejected = new List<string>();
        var seen = new HashSet<string>();
        var notes = new List<string>();

        foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > 1))
        {
            var key = row.Cell(keyCol).GetString().Trim();
            var value = row.Cell(newCol).GetString().Trim().Normalize(NormalizationForm.FormC);
            var note = noteCol > 0 ? row.Cell(noteCol).GetString().Trim() : "";
            if (note.Length > 0) notes.Add($"{key}: {note}");
            if (value.Length == 0) continue;

            string? reason =
                !english.ContainsKey(key) ? "unknown key" :
                seen.Contains(key) ? "key appears more than once" :
                value.Contains('<') || value.Contains('>') ? "contains < or > (markup is not allowed)" :
                HasStrayBrace(value) ? "contains a { or } that is not part of a placeholder such as {0}" :
                Placeholders(value) != Placeholders(english[key]) ? $"placeholders differ from the English ({Placeholders(english[key])})" :
                !yo.ContainsKey(key) ? "key missing from the Yorùbá file" :
                null;
            if (reason is not null) { rejected.Add($"row {row.RowNumber()} {key}: {reason}"); continue; }
            seen.Add(key);

            if (yo[key].Value == value && !yo[key].NullRef) { unchanged++; continue; }
            updated++;
            if (!checkOnly) yoFile.Set(key, value);
        }

        if (!checkOnly && updated > 0) yoFile.Save();
        Console.WriteLine($"{(checkOnly ? "check: would update" : "updated")} {updated}, unchanged {unchanged}, rejected {rejected.Count}");
        foreach (var r in rejected) Console.WriteLine("rejected " + r);
        foreach (var n in notes) Console.WriteLine("note " + n);
        return rejected.Count == 0 ? 0 : 1;
    }

    public static int Verify(string resources)
    {
        var en = ResxFile.Load(resources, EnFile).Entries;
        var yo = ResxFile.Load(resources, YoFile).Entries;
        var problems = new List<string>();
        foreach (var (name, list) in new[] { (EnFile, en), (YoFile, yo) })
            foreach (var e in list.Where(e => e.NullRef || string.IsNullOrWhiteSpace(e.Value)))
                problems.Add($"{name}: {e.Key} has no value");
        var enKeys = en.Select(e => e.Key).ToHashSet();
        var yoKeys = yo.Select(e => e.Key).ToHashSet();
        problems.AddRange(enKeys.Except(yoKeys).Select(k => $"{YoFile}: missing {k}"));
        problems.AddRange(yoKeys.Except(enKeys).Select(k => $"{YoFile}: {k} is not in {EnFile}"));
        foreach (var (name, list) in new[] { (EnFile, en), (YoFile, yo) })
            foreach (var e in list.Where(e => !e.NullRef && !string.IsNullOrEmpty(e.Value)))
            {
                try { _ = string.Format(e.Value!, new object[10]); }
                catch (FormatException) { problems.Add($"{name}: {e.Key} has a {{ or }} that is not a placeholder"); }
            }
        foreach (var p in problems) Console.WriteLine(p);
        Console.WriteLine(problems.Count == 0 ? $"verify: {enKeys.Count} keys ok" : $"verify: {problems.Count} problems");
        return problems.Count == 0 ? 0 : 1;
    }

    // Words that may stay in markup untranslated: names of sites and products, and the language selector's labels.
    static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "YorubaWord", "YorubaWord.com", "YorubaName.com", "IgboNames.com", "TTSYoruba.com", "WriteYoruba.com",
        "YorubaLyrics.com", "YorubaMelody",
        "English", "Yorùbá", "EN", "YOR",
    };

    static readonly Regex Word = new(@"[\p{L}][\p{L}\p{M}.]*[\p{L}\p{M}]", RegexOptions.Compiled);

    public static int Audit(string[] paths)
    {
        if (paths.Length == 0) paths = [Cli.DefaultPages];
        var files = paths.SelectMany(p => Directory.Exists(p)
            ? Directory.GetFiles(p, "*.cshtml", SearchOption.AllDirectories)
            : File.Exists(p) ? [p] : throw new UsageException($"not found: {p}")).OrderBy(f => f, StringComparer.Ordinal);

        var findings = 0;
        foreach (var file in files)
        {
            var original = File.ReadAllText(file);
            var text = Blank(original);
            foreach (var (index, value) in Texts(text))
            {
                var line = original.AsSpan(0, index).Count('\n') + 1;
                Console.WriteLine($"{file}:{line}: {value}");
                findings++;
            }
        }
        Console.WriteLine($"audit: {findings} findings");
        return findings == 0 ? 0 : 1;
    }

    // Replaces everything that is not user-facing markup text with spaces, keeping offsets and newlines.
    static string Blank(string s)
    {
        var chars = s.ToCharArray();
        void Clear(int start, int end) { for (var i = start; i < end && i < chars.Length; i++) if (chars[i] != '\n' && chars[i] != '\r') chars[i] = ' '; }

        foreach (var pattern in new[] { @"@\*.*?\*@", @"<!--.*?-->", @"<script\b.*?</script>", @"<style\b.*?</style>" })
            foreach (Match m in Regex.Matches(s, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase)) Clear(m.Index, m.Index + m.Length);

        // Razor directives (their generic types look like tags).
        foreach (Match m in Regex.Matches(s, @"^[ \t]*@(inject|using|model|page|addTagHelper|namespace|implements|inherits)\b[^\n]*", RegexOptions.Multiline))
            Clear(m.Index, m.Index + m.Length);

        // Elements marked data-l10n-skip, with everything inside them.
        foreach (Match m in Regex.Matches(s, @"<(\w+)\b[^>]*\bdata-l10n-skip\b[^>]*>"))
        {
            var tag = m.Groups[1].Value;
            var depth = 1;
            var at = m.Index + m.Length;
            var tags = new Regex($@"<(/?){tag}\b[^>]*>", RegexOptions.IgnoreCase);
            for (var t = tags.Match(s, at); t.Success && depth > 0; t = t.NextMatch())
            {
                depth += t.Groups[1].Value == "/" ? -1 : 1;
                at = t.Index + t.Length;
            }
            Clear(m.Index, at);
        }

        // Razor code blocks: @{ ... }, @functions { ... }, @section X { is markup, so only these two.
        foreach (Match m in Regex.Matches(s, @"@(\{|functions\s*\{)"))
        {
            var depth = 0;
            var i = m.Index + m.Length - 1;
            for (; i < s.Length; i++)
            {
                if (s[i] == '{') depth++;
                else if (s[i] == '}' && --depth == 0) break;
            }
            Clear(m.Index, i + 1);
        }
        return new string(chars);
    }

    static readonly Regex RazorLine = new(@"^\s*(@(if|else|foreach|for|while|switch|using|inject|model|page|await|section|addTagHelper|implements|namespace)\b.*|[{}]+|else\b.*|\}\s*else\b.*|case\b.*|break;|default:)\s*$", RegexOptions.Compiled);
    // C# statements inside Razor code blocks: declarations, loops, null-conditional chains, method calls.
    static readonly Regex CSharpLine = new(@"^\s*((var|if|foreach|for|while|return|switch|using)\b.*|.*;\s*|.*(\?\.|\?\?|=>|\(\)\.).*)$", RegexOptions.Compiled);
    static readonly Regex RazorExpr = new(@"@\((?>[^()]+|\((?<d>)|\)(?<-d>))*\)|@[A-Za-z_][\w.]*(?:\[[^\]]*\]|\((?>[^()]+|\((?<d>)|\)(?<-d>))*\))*(?:\.[A-Za-z_]\w*(?:\[[^\]]*\]|\([^)]*\))*)*", RegexOptions.Compiled);
    static readonly Regex Attr = new(@"\b(placeholder|title|alt|aria-label|value)\s*=\s*""([^""]*)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static IEnumerable<(int Index, string Value)> Texts(string s)
    {
        // Text between tags.
        foreach (Match m in Regex.Matches(s, @">([^<>]+)<"))
        {
            var offset = m.Groups[1].Index;
            foreach (var part in m.Groups[1].Value.Split('\n'))
            {
                var found = Visible(part);
                if (found is not null) yield return (offset, found);
                offset += part.Length + 1;
            }
        }
        // Attributes a visitor reads or hears.
        foreach (Match m in Attr.Matches(s))
        {
            if (m.Groups[1].Value.Equals("value", StringComparison.OrdinalIgnoreCase)) continue;
            var found = Visible(m.Groups[2].Value);
            if (found is not null) yield return (m.Groups[2].Index, found);
        }
    }

    static string? Visible(string raw)
    {
        if (RazorLine.IsMatch(raw) || CSharpLine.IsMatch(raw)) return null;
        var t = RazorExpr.Replace(raw, " ");
        t = Regex.Replace(t, @"&[#\w]+;", " ");
        t = Regex.Replace(t, @"\S+@\S+\.\S+|https?://\S+|\+?\d[\d\s()-]{6,}", " ");
        var words = Word.Matches(t).Select(w => w.Value).ToList();
        if (words.Count == 0 || words.All(Allowed.Contains)) return null;
        return Regex.Replace(t.Trim(), @"\s+", " ");
    }
}

static class SelfTest
{
    static int passed;
    static readonly List<string> failures = [];

    static void Check(bool ok, string what)
    {
        if (ok) passed++; else failures.Add(what);
    }

    const string Header = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<root>\r\n  <resheader name=\"resmimetype\">\r\n    <value>text/microsoft-resx</value>\r\n  </resheader>\r\n";

    static string Data(string key, string value, string? comment) =>
        $"  <data name=\"{key}\" xml:space=\"preserve\">\r\n    <value>{value}</value>\r\n" +
        (comment is null ? "" : $"    <comment>{comment}</comment>\r\n") + "  </data>\r\n";

    static string Fixture(string dir, bool yoMissingB = false, bool yoEmptyB = false)
    {
        var res = Path.Combine(dir, "Resources");
        Directory.CreateDirectory(res);
        File.WriteAllText(Path.Combine(res, "Messages.resx"),
            Header + Data("a", "Hello {0}", "Home, greeting. Suggested Yorùbá: Báwo {0}") + Data("b", "Bye", null) + "</root>", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(res, "Messages.yo.resx"),
            Header + Data("a", "Ẹ kú {0}", "Home, greeting. Suggested Yorùbá: Báwo {0}") + (yoMissingB ? "" : Data("b", yoEmptyB ? "" : "Bye", null)) + "</root>", new UTF8Encoding(false));
        return res;
    }

    static int Quiet(Func<int> run)
    {
        var (o, e) = (Console.Out, Console.Error);
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);
        try { return run(); } finally { Console.SetOut(o); Console.SetError(e); }
    }

    static string YoValue(string res, string key) =>
        XDocument.Load(Path.Combine(res, "Messages.yo.resx")).Root!.Elements("data")
            .First(d => (string?)d.Attribute("name") == key).Element("value")!.Value;

    static XLWorkbook Fill(string exported, Dictionary<string, string> values, params (string Key, string Value)[] extra)
    {
        var wb = new XLWorkbook(exported);
        var ws = wb.Worksheet("Translations");
        var col = ws.Row(1).CellsUsed().First(c => c.GetString() == "New Yorùbá translation").Address.ColumnNumber;
        foreach (var row in ws.RowsUsed().Skip(1))
            if (values.TryGetValue(row.Cell(1).GetString(), out var v)) row.Cell(col).Value = v;
        var next = ws.LastRowUsed()!.RowNumber() + 1;
        foreach (var (k, v) in extra) { ws.Cell(next, 1).Value = k; ws.Cell(next, col).Value = v; next++; }
        return wb;
    }

    public static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "l10n-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            // export
            var res = Fixture(Path.Combine(root, "x"));
            var book = Path.Combine(root, "export.xlsx");
            Check(Quiet(() => Commands.Export(res, book)) == 0, "export exits 0");
            using (var wb = new XLWorkbook(book))
            {
                var ws = wb.Worksheet("Translations");
                var header = string.Join(" | ", ws.Row(1).CellsUsed().Select(c => c.GetString()));
                Check(header == "Key | Page | Where on the page | Link | English | Current Yorùbá | Suggested Yorùbá | New Yorùbá translation | Notes for the developer", "export header: " + header);
                Check(ws.RowsUsed().Count() == 3, "export has two data rows");
                Check(ws.Cell(2, 1).GetString() == "a" && ws.Cell(2, 6).GetString() == "Ẹ kú {0}", "row a shows current Yorùbá");
                Check(ws.Cell(2, 3).GetString() == "Home, greeting.", "row a shows its comment without the suggestion");
                Check(ws.Cell(2, 7).GetString() == "Báwo {0}", "row a shows its suggestion in its own column");
                Check(ws.Cell(3, 7).GetString() == "", "row b has no suggestion");
                Check(ws.Cell(3, 1).GetString() == "b" && ws.Cell(3, 6).GetString() == "", "row b: Yorùbá equal to English shows blank");
                Check(wb.Worksheets.Contains("Instructions"), "Instructions sheet exists");
                Check(ws.IsProtected, "Translations sheet is protected");
                Check(!ws.Cell(2, 8).Style.Protection.Locked && !ws.Cell(2, 9).Style.Protection.Locked, "columns H-I are unlocked");
                Check(ws.Cell(2, 7).Style.Protection.Locked, "the suggestion column is locked");
                var info = string.Join("\n", wb.Worksheet("Instructions").Column(1).CellsUsed().Select(c => c.GetString()));
                Check(!info.Contains("send the file back") && !info.Contains("attached"), "instructions are for a shared sheet");
                Check(info.Contains("Suggested Yorùbá") && info.Contains("Ìtumọ̀ {0}") && info.Contains("Whenever a batch is ready, add a comment on the task and tag me"), "instructions cover suggestions, a placeholder example and batch notifications");
                Check(ws.Cell(2, 5).Style.Protection.Locked && ws.Cell(2, 1).Style.Protection.Locked, "key and English are locked");
            }

            // import: one unknown key, NFD input
            var nfd = "O dàbọ̀".Normalize(NormalizationForm.FormD);
            var filled = Path.Combine(root, "filled.xlsx");
            using (var wb = Fill(book, new() { ["a"] = "Báwo {0}", ["b"] = nfd }, ("zzz", "x"))) wb.SaveAs(filled);
            var enBytes = File.ReadAllBytes(Path.Combine(res, "Messages.resx"));
            var yoBytes = File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx"));
            Check(Quiet(() => Commands.Import(filled, res, checkOnly: true)) == 1, "import --check exits 1 on an unknown key");
            Check(File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx")).SequenceEqual(yoBytes), "import --check writes nothing");
            Check(Quiet(() => Commands.Import(filled, res, checkOnly: false)) == 1, "import exits 1 when a row is rejected");
            Check(YoValue(res, "a") == "Báwo {0}", "import updates a");
            Check(YoValue(res, "b") == "O dàbọ̀".Normalize(NormalizationForm.FormC), "import stores NFC");
            Check(File.ReadAllBytes(Path.Combine(res, "Messages.resx")).SequenceEqual(enBytes), "import never touches English");
            var yoDoc = XDocument.Load(Path.Combine(res, "Messages.yo.resx"));
            Check(string.Join(",", yoDoc.Root!.Elements("data").Select(d => (string?)d.Attribute("name"))) == "a,b", "key order kept");
            Check(yoDoc.Root.Elements("data").First().Element("comment")?.Value == "Home, greeting. Suggested Yorùbá: Báwo {0}", "comments kept");

            // import: placeholder mismatch and markup are rejected, nothing changes
            var bad = Path.Combine(root, "bad.xlsx");
            using (var wb = Fill(book, new() { ["a"] = "Báwo {1}", ["b"] = "<b>O dàbọ̀</b>" })) wb.SaveAs(bad);
            yoBytes = File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx"));
            Check(Quiet(() => Commands.Import(bad, res, checkOnly: false)) == 1, "bad rows exit 1");
            Check(File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx")).SequenceEqual(yoBytes), "bad rows change nothing");

            // import: a filled suggestion column is never imported on its own
            var suggestedOnly = Path.Combine(root, "suggested.xlsx");
            using (var wb = new XLWorkbook(book))
            {
                wb.Worksheet("Translations").Cell(3, 7).Value = "Ó dàbọ̀";
                wb.SaveAs(suggestedOnly);
            }
            yoBytes = File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx"));
            Check(Quiet(() => Commands.Import(suggestedOnly, res, checkOnly: false)) == 0, "a suggestion alone imports nothing and exits 0");
            Check(File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx")).SequenceEqual(yoBytes), "a suggestion alone changes nothing");

            // import: a stray brace would make string.Format throw on every page, so it is rejected
            var braces = Path.Combine(root, "braces.xlsx");
            using (var wb = Fill(book, new() { ["a"] = "Báwo {0} {" })) wb.SaveAs(braces);
            yoBytes = File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx"));
            Check(Quiet(() => Commands.Import(braces, res, checkOnly: false)) == 1, "a stray { is rejected");
            using (var wb = Fill(book, new() { ["a"] = "Báwo {0} }" })) wb.SaveAs(braces);
            Check(Quiet(() => Commands.Import(braces, res, checkOnly: false)) == 1, "a stray } is rejected");
            Check(File.ReadAllBytes(Path.Combine(res, "Messages.yo.resx")).SequenceEqual(yoBytes), "stray braces change nothing");

            // import: a rejected row does not block a later valid row for the same key
            var retry = Path.Combine(root, "retry.xlsx");
            using (var wb = Fill(book, new() { ["a"] = "Báwo {1}" }, ("a", "Ẹ n lẹ {0}"))) wb.SaveAs(retry);
            Quiet(() => Commands.Import(retry, res, checkOnly: false));
            Check(YoValue(res, "a") == "Ẹ n lẹ {0}", "a later valid row for a rejected key is imported");

            // import: rows shuffled and one deleted still match by key
            var shuffled = Path.Combine(root, "shuffled.xlsx");
            using (var src = new XLWorkbook(book))
            using (var wb = new XLWorkbook())
            {
                var from = src.Worksheet("Translations");
                var to = wb.AddWorksheet("Translations");
                for (var c = 1; c <= 9; c++) to.Cell(1, c).Value = from.Cell(1, c).GetString();
                to.Cell(2, 1).Value = "b";
                to.Cell(2, 8).Value = "Ó dìgbà";
                wb.SaveAs(shuffled);
            }
            Check(Quiet(() => Commands.Import(shuffled, res, checkOnly: false)) == 0, "shuffled import exits 0");
            Check(YoValue(res, "b") == "Ó dìgbà" && YoValue(res, "a") == "Ẹ n lẹ {0}", "shuffled import matches by key");

            // verify
            Check(Quiet(() => Commands.Verify(Fixture(Path.Combine(root, "v1")))) == 0, "verify passes on matching files");
            Check(Quiet(() => Commands.Verify(Fixture(Path.Combine(root, "v2"), yoMissingB: true))) == 1, "verify fails on a missing key");
            Check(Quiet(() => Commands.Verify(Fixture(Path.Combine(root, "v3"), yoEmptyB: true))) == 1, "verify fails on an empty value");
            var v4 = Fixture(Path.Combine(root, "v4"));
            var v4yo = Path.Combine(v4, "Messages.yo.resx");
            File.WriteAllText(v4yo, File.ReadAllText(v4yo).Replace("Ẹ kú {0}", "Ẹ kú {0} {"));
            Check(Quiet(() => Commands.Verify(v4)) == 1, "verify fails on a value string.Format cannot use");

            // audit
            var page = Path.Combine(root, "Page.cshtml");
            File.WriteAllText(page, "@page\n@inject Microsoft.Extensions.Localization.IStringLocalizer<Messages> Localizer\n<p>@Localizer[\"x\"]</p>\n<h2>YorubaWord</h2>\n<a href=\"https://www.yorubaname.com\">YorubaName.com</a>\n<div data-l10n-skip><p>Legal words <b>here</b></p></div>\n<script>var s = 'Script text';</script>\n<style>.x{content:'Style text'}</style>\n<p>Hello there</p>\n@if (Model.Ok)\n{\n    var first = Model.Items.FirstOrDefault()?.Name ?? \"x\";\n    foreach (var item in Model.Items.Take(7))\n    {\n        <p>@item</p>\n    }\n}\n");
            var output = new StringWriter();
            var outBefore = Console.Out;
            Console.SetOut(output);
            int auditExit;
            try { auditExit = Commands.Audit([page]); } finally { Console.SetOut(outBefore); }
            var found = output.ToString();
            Check(auditExit == 1, "audit exits 1 when it finds text");
            Check(found.Contains(":9: Hello there"), "audit reports file:line: text");
            Check(!found.Contains("YorubaWord") && !found.Contains("YorubaName.com"), "audit ignores allow-listed names");
            Check(!found.Contains("Localizer"), "audit ignores @inject lines");
            Check(!found.Contains("FirstOrDefault") && !found.Contains("foreach"), "audit ignores C# statements in code blocks");
            Check(!found.Contains("Legal") && !found.Contains("Script text") && !found.Contains("Style text"), "audit skips data-l10n-skip, script and style");
        }
        catch (Exception e)
        {
            failures.Add("threw: " + e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }

        foreach (var f in failures) Console.WriteLine("FAIL " + f);
        Console.WriteLine($"selftest: {passed} passed, {failures.Count} failed");
        return failures.Count == 0 ? 0 : 1;
    }
}
