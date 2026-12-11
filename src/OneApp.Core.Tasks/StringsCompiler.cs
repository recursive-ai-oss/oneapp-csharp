using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OneApp.Core.Tasks;

/// <summary>
/// Turns strings files (<c>Strings.json</c> and <c>Strings.ar.json</c>, listed as <c>OneAppStrings</c> items) into one typed class per base name:
/// a property for each plain string, a method for each string with <c>{placeholders}</c>, and the culture switch, direction and formatting around them.
/// Every file is checked against the neutral one. It runs as a build step, not as a compiler plug-in, so the class is an ordinary source file that every
/// other tool in the build (including the markup compiler) sees.
/// </summary>
internal static class StringsCompiler
{
    /// <summary>The result of compiling a set of strings files.</summary>
    internal sealed class Result
    {
        /// <summary>What went wrong or looks wrong, in file order.</summary>
        public List<Problem> Problems { get; } = new List<Problem>();

        /// <summary>The generated sources: a file name and its text.</summary>
        public List<KeyValuePair<string, string>> Sources { get; } = new List<KeyValuePair<string, string>>();

        /// <summary>Whether any problem is an error.</summary>
        public bool HasErrors => Problems.Any(p => p.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>One strings file as the build gives it.</summary>
    internal sealed class SourceFile
    {
        public SourceFile(string path, string text)
        {
            Path = path;
            Text = text;
        }

        public string Path { get; }

        public string Text { get; }
    }

    /// <summary>Compiles every group of files (one per base name).</summary>
    /// <param name="files">The strings files.</param>
    /// <param name="ns">The namespace of the generated classes.</param>
    /// <param name="neutralCulture">The culture of the files with no culture in their name.</param>
    internal static Result Compile(IReadOnlyList<SourceFile> files, string ns, string neutralCulture)
    {
        var result = new Result();
        Generate(result, files.ToList(), new Globals(string.IsNullOrWhiteSpace(ns) ? "App" : ns.Trim(), string.IsNullOrWhiteSpace(neutralCulture) ? "en" : neutralCulture.Trim()));
        return result;
    }

    internal enum DiagnosticSeverity
    {
        Warning,
        Error,
    }

    internal sealed class Problem
    {
        public string Id = "";
        public DiagnosticSeverity Severity;
        public string File = "";
        public string Message = "";
        public int Line;
    }

    private sealed class DiagnosticDescriptor
    {
        public string Id = "";
        public string Message = "";
        public DiagnosticSeverity Severity;
    }

    private static class Diagnostic
    {
        public static Problem Create(DiagnosticDescriptor d, string file, params object[] args) =>
            new Problem { Id = d.Id, Severity = d.Severity, File = file, Message = string.Format(CultureInfo.InvariantCulture, d.Message, args) };
    }

    private sealed class Sink
    {
        public Sink(Result result) => Result = result;

        public Result Result { get; }

        public void ReportDiagnostic(Problem p) => Result.Problems.Add(p);

        public void AddSource(string name, string text) => Result.Sources.Add(new KeyValuePair<string, string>(name, text));
    }

    private static class SyntaxFacts
    {
        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "do", "double",
            "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal",
            "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return",
            "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
            "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
        };

        public static bool IsKeyword(string name) => Keywords.Contains(name);

        public static bool IsValidIdentifier(string name) =>
            name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_') && name.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    private sealed class Globals
    {
        public Globals(string ns, string neutral)
        {
            Namespace = ns;
            Neutral = neutral;
        }

        public string Namespace { get; }

        public string Neutral { get; }
    }

    private sealed class Table
    {
        public string Culture = "";
        public string Path = "";
        public List<KeyValuePair<string, string>> Entries = new List<KeyValuePair<string, string>>();
    }

    private sealed class Key
    {
        public string Name = "";
        public string Member = "";
        public List<string> Placeholders = new List<string>();
        public List<string> Neutral = new List<string>();
    }

    private static readonly Regex CultureTag = new Regex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
    {
        "Current", "For", "Changed", "SetCulture", "Best", "Cultures", "NeutralCulture", "CultureName", "Culture", "Lang", "Dir", "IsRtl",
        "Date", "Number", "ToString", "Equals", "GetHashCode", "GetType", "Finalize", "MemberwiseClone",
    };

    private static void Generate(Result result, List<SourceFile> files, Globals globals)
    {
        var spc = new Sink(result);
        var groups = new Dictionary<string, List<Table>>(StringComparer.Ordinal);
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(file.Path);
            var tokens = name.Split('.');
            var culture = globals.Neutral;
            var baseName = name;
            var isNeutral = true;
            if (tokens.Length >= 2 && CultureTag.IsMatch(tokens[tokens.Length - 1]))
            {
                culture = tokens[tokens.Length - 1];
                baseName = string.Join(".", tokens.Take(tokens.Length - 1));
                isNeutral = false;
            }

            if (!SyntaxFacts.IsValidIdentifier(baseName) || SyntaxFacts.IsKeyword(baseName))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0006", "'{0}' is not a valid C# class name, so no strings class can be made from the file '{1}'. Name the file like the class: Strings.json, Strings.ar.json.", DiagnosticSeverity.Error), FileLocation(file.Path), baseName, System.IO.Path.GetFileName(file.Path)));
                continue;
            }

            var entries = Parse(file, spc);
            if (entries is null)
            {
                continue;
            }

            if (!groups.TryGetValue(baseName, out var list))
            {
                groups[baseName] = list = new List<Table>();
            }

            list.Add(new Table { Culture = isNeutral ? globals.Neutral : culture, Path = file.Path, Entries = entries });
        }

        foreach (var group in groups)
        {
            var neutral = group.Value.FirstOrDefault(t => string.Equals(t.Culture, globals.Neutral, StringComparison.OrdinalIgnoreCase) && IsNeutralFile(t.Path, group.Key));
            if (neutral is null)
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0007", "'{0}' has translations but no {0}.json with the neutral strings. Add it: it holds every key, in the language the app is written in.", DiagnosticSeverity.Error), FileLocation(group.Value[0].Path), group.Key));
                continue;
            }

            Emit(spc, group.Key, neutral, group.Value.Where(t => !ReferenceEquals(t, neutral)).OrderBy(t => t.Culture, StringComparer.Ordinal).ToList(), globals);
        }
    }

    private static bool IsNeutralFile(string path, string baseName) =>
        string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), baseName, StringComparison.Ordinal);

    private static void Emit(Sink spc, string className, Table neutral, List<Table> translations, Globals globals)
    {
        var errors = false;
        var keys = new List<Key>();
        var byMember = new Dictionary<string, Key>(StringComparer.Ordinal);
        foreach (var entry in neutral.Entries)
        {
            var member = MemberName(entry.Key);
            if (member.Length == 0 || char.IsDigit(member[0]))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0006", "The key '{0}' does not make a C# member name. Start keys with a letter and use letters, digits, '.', '_' or '-'.", DiagnosticSeverity.Error), FileLocation(neutral.Path), entry.Key));
                errors = true;
                continue;
            }

            if (Reserved.Contains(member) || member == className)
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0004", "The key '{0}' would be the member '{1}', which the strings class already has. Rename the key.", DiagnosticSeverity.Error), FileLocation(neutral.Path), entry.Key, member));
                errors = true;
                continue;
            }

            if (byMember.TryGetValue(member, out var other))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0004", "The keys '{0}' and '{1}' both become the member '{2}'. Rename one.", DiagnosticSeverity.Error), FileLocation(neutral.Path), other.Name, entry.Key, member));
                errors = true;
                continue;
            }

            var key = new Key { Name = entry.Key, Member = member };
            if (!TryTemplate(entry.Value, key.Neutral, key.Placeholders, out var problem))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0006", "The string '{0}' {1}. Write {{name}} with a letter-first name, and {{{{ or }}}} for a literal brace.", DiagnosticSeverity.Error), FileLocation(neutral.Path), entry.Key, problem));
                errors = true;
                continue;
            }

            byMember[member] = key;
            keys.Add(key);
        }

        var neutralKeys = new HashSet<string>(keys.Select(k => k.Name), StringComparer.Ordinal);
        var allNeutral = new HashSet<string>(neutral.Entries.Select(e => e.Key), StringComparer.Ordinal);
        var perCulture = new List<Dictionary<string, List<string>>>();
        foreach (var t in translations)
        {
            var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in t.Entries)
            {
                seen.Add(entry.Key);
                if (!allNeutral.Contains(entry.Key))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0001", "The key '{0}' in {1} is not in {2}.json. Add it there (the neutral file holds every key) or remove it here.", DiagnosticSeverity.Error), FileLocation(t.Path), entry.Key, System.IO.Path.GetFileName(t.Path), className));
                    errors = true;
                    continue;
                }

                var key = keys.FirstOrDefault(k => k.Name == entry.Key);
                if (key is null)
                {
                    continue;
                }

                var parts = new List<string>();
                var placeholders = new List<string>();
                if (!TryTemplate(entry.Value, parts, placeholders, out var problem))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0006", "The string '{0}' {1}. Write {{name}} with a letter-first name, and {{{{ or }}}} for a literal brace.", DiagnosticSeverity.Error), FileLocation(t.Path), entry.Key, problem));
                    errors = true;
                    continue;
                }

                if (!key.Placeholders.OrderBy(p => p, StringComparer.Ordinal).SequenceEqual(placeholders.OrderBy(p => p, StringComparer.Ordinal), StringComparer.Ordinal))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0003", "The string '{0}' in {1} uses {2}, but the neutral string uses {3}. The same names must appear in every language.", DiagnosticSeverity.Error), FileLocation(t.Path), entry.Key, System.IO.Path.GetFileName(t.Path), Names(placeholders), Names(key.Placeholders)));
                    errors = true;
                    continue;
                }

                values[entry.Key] = parts;
            }

            foreach (var k in keys.Where(k => !seen.Contains(k.Name)))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0002", "The key '{0}' has no translation in {1}; the neutral text is shown there.", DiagnosticSeverity.Warning), FileLocation(t.Path), k.Name, System.IO.Path.GetFileName(t.Path)));
            }

            perCulture.Add(values);
        }

        if (errors)
        {
            return;
        }

        var cultures = new List<string> { neutral.Culture };
        cultures.AddRange(translations.Select(t => t.Culture));
        spc.AddSource(className + ".Strings.g.cs", Write(className, globals.Namespace, cultures, keys, perCulture));
    }

    private static string Names(List<string> names) => names.Count == 0 ? "no placeholders" : string.Join(", ", names.OrderBy(n => n, StringComparer.Ordinal).Select(n => "{" + n + "}"));

    private static string Write(string cls, string ns, List<string> cultures, List<Key> keys, List<Dictionary<string, List<string>>> perCulture)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("namespace " + ns + ";");
        sb.AppendLine();
        sb.AppendLine("/// <summary>The app's strings in one language, generated from the strings files. <see cref=\"Current\"/> is the language in use; <see cref=\"SetCulture\"/> switches it.</summary>");
        sb.AppendLine("[global::System.CodeDom.Compiler.GeneratedCode(\"OneApp.Core.Tasks\", \"1.0\")]");
        sb.AppendLine("public sealed partial class " + cls);
        sb.AppendLine("{");
        sb.AppendLine("    private static readonly string[] s_cultures = { " + string.Join(", ", cultures.Select(Lit)) + " };");
        sb.AppendLine("    private static readonly " + cls + "?[] s_instances = new " + cls + "?[" + cultures.Count.ToString(CultureInfo.InvariantCulture) + "];");
        sb.AppendLine("    private static " + cls + "? s_current;");
        sb.AppendLine("    private readonly int _i;");
        sb.AppendLine();
        sb.AppendLine("    private " + cls + "(int index)");
        sb.AppendLine("    {");
        sb.AppendLine("        _i = index;");
        sb.AppendLine("        CultureName = s_cultures[index];");
        sb.AppendLine("        Culture = global::OneApp.Localization.CultureSupport.Get(CultureName);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The language the strings are written in, which every other language falls back to.</summary>");
        sb.AppendLine("    public static string NeutralCulture => s_cultures[0];");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The languages the app has strings for, the neutral one first.</summary>");
        sb.AppendLine("    public static global::System.Collections.Generic.IReadOnlyList<string> Cultures => s_cultures;");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The strings in use. Starts as the neutral language; <see cref=\"SetCulture\"/> changes it.</summary>");
        sb.AppendLine("    public static " + cls + " Current => s_current ??= For(s_cultures[0]);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Raised on the thread that called <see cref=\"SetCulture\"/> after <see cref=\"Current\"/> changed. A component copies the new strings into its state, which updates every text that reads them.</summary>");
        sb.AppendLine("    public static event global::System.Action<" + cls + ">? Changed;");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The strings for a language, without switching to it.</summary>");
        sb.AppendLine("    /// <param name=\"cultureName\">A tag from <see cref=\"Cultures\"/>, or one close to it (<c>ar-EG</c> gives <c>ar</c>); anything else gives the neutral language.</param>");
        sb.AppendLine("    /// <returns>The strings; the same instance every time for one language.</returns>");
        sb.AppendLine("    public static " + cls + " For(string? cultureName)");
        sb.AppendLine("    {");
        sb.AppendLine("        var tag = global::OneApp.Localization.CultureSupport.Best(cultureName, s_cultures);");
        sb.AppendLine("        var index = global::System.Array.IndexOf(s_cultures, tag);");
        sb.AppendLine("        return s_instances[index] ??= new " + cls + "(index);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The supported tag nearest to a requested one: an exact match, then the same language, then the neutral one.</summary>");
        sb.AppendLine("    /// <param name=\"cultureName\">The tag the person or the system asked for; may be null.</param>");
        sb.AppendLine("    /// <returns>A tag from <see cref=\"Cultures\"/>.</returns>");
        sb.AppendLine("    public static string Best(string? cultureName) => global::OneApp.Localization.CultureSupport.Best(cultureName, s_cultures);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Switches the language: <see cref=\"Current\"/> becomes its strings, the process's default culture and UI culture follow (so dates and numbers formatted anywhere follow too), and <see cref=\"Changed\"/> is raised. Does nothing when it is already in use.</summary>");
        sb.AppendLine("    /// <param name=\"cultureName\">A tag from <see cref=\"Cultures\"/>, or one close to it; anything else gives the neutral language.</param>");
        sb.AppendLine("    /// <returns>The strings now in use.</returns>");
        sb.AppendLine("    public static " + cls + " SetCulture(string? cultureName)");
        sb.AppendLine("    {");
        sb.AppendLine("        var next = For(cultureName);");
        sb.AppendLine("        if (ReferenceEquals(next, s_current))");
        sb.AppendLine("        {");
        sb.AppendLine("            return next;");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        s_current = next;");
        sb.AppendLine("        global::System.Globalization.CultureInfo.DefaultThreadCurrentCulture = next.Culture;");
        sb.AppendLine("        global::System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = next.Culture;");
        sb.AppendLine("        global::System.Globalization.CultureInfo.CurrentCulture = next.Culture;");
        sb.AppendLine("        global::System.Globalization.CultureInfo.CurrentUICulture = next.Culture;");
        sb.AppendLine("        Changed?.Invoke(next);");
        sb.AppendLine("        return next;");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>This language's tag, such as <c>ar</c>: the value for the <c>lang</c> attribute.</summary>");
        sb.AppendLine("    public string CultureName { get; }");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The language's culture, for formatting. The invariant culture when the app is built with invariant globalization (see <c>CultureSupport.HasCultureData</c>).</summary>");
        sb.AppendLine("    public global::System.Globalization.CultureInfo Culture { get; }");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>The same as <see cref=\"CultureName\"/>, named for markup: <c>lang=\"{T.Lang}\"</c>.</summary>");
        sb.AppendLine("    public string Lang => CultureName;");
        sb.AppendLine();
        sb.AppendLine("    /// <summary><c>rtl</c> or <c>ltr</c>: the value for the <c>dir</c> attribute, so the layout mirrors for right-to-left languages.</summary>");
        sb.AppendLine("    public string Dir => global::OneApp.Localization.TextDirection.Of(CultureName);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Whether this language is written right to left.</summary>");
        sb.AppendLine("    public bool IsRtl => global::OneApp.Localization.TextDirection.IsRightToLeft(CultureName);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Formats a date or time in this language.</summary>");
        sb.AppendLine("    /// <param name=\"value\">The moment.</param>");
        sb.AppendLine("    /// <param name=\"format\">A standard or custom format; <c>d</c> is the short date.</param>");
        sb.AppendLine("    /// <returns>The text.</returns>");
        sb.AppendLine("    public string Date(global::System.DateTimeOffset value, string format = \"d\") => value.ToString(format, Culture);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Formats a date or time in this language.</summary>");
        sb.AppendLine("    /// <param name=\"value\">The moment.</param>");
        sb.AppendLine("    /// <param name=\"format\">A standard or custom format; <c>d</c> is the short date.</param>");
        sb.AppendLine("    /// <returns>The text.</returns>");
        sb.AppendLine("    public string Date(global::System.DateTime value, string format = \"d\") => value.ToString(format, Culture);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Formats a number in this language: its digits' separators and grouping.</summary>");
        sb.AppendLine("    /// <param name=\"value\">The number.</param>");
        sb.AppendLine("    /// <param name=\"format\">A standard or custom numeric format; <c>N0</c> groups thousands with no decimals.</param>");
        sb.AppendLine("    /// <returns>The text.</returns>");
        sb.AppendLine("    public string Number(double value, string format = \"N0\") => value.ToString(format, Culture);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Formats a number in this language: its digits' separators and grouping.</summary>");
        sb.AppendLine("    /// <param name=\"value\">The number.</param>");
        sb.AppendLine("    /// <param name=\"format\">A standard or custom numeric format; <c>N0</c> groups thousands with no decimals.</param>");
        sb.AppendLine("    /// <returns>The text.</returns>");
        sb.AppendLine("    public string Number(long value, string format = \"N0\") => value.ToString(format, Culture);");
        sb.AppendLine();
        sb.AppendLine("    /// <summary>Formats a number in this language: its digits' separators and grouping.</summary>");
        sb.AppendLine("    /// <param name=\"value\">The number.</param>");
        sb.AppendLine("    /// <param name=\"format\">A standard or custom numeric format; <c>N0</c> groups thousands with no decimals.</param>");
        sb.AppendLine("    /// <returns>The text.</returns>");
        sb.AppendLine("    public string Number(decimal value, string format = \"N0\") => value.ToString(format, Culture);");

        foreach (var key in keys)
        {
            sb.AppendLine();
            sb.AppendLine("    /// <summary>" + XmlText(string.Concat(key.Neutral.Select(p => p.Length > 0 && p[0] == '\u0001' ? "{" + p.Substring(1) + "}" : p))) + "</summary>");
            var parameters = key.Placeholders.Select(p => "string " + ParamName(p)).ToList();
            foreach (var p in key.Placeholders)
            {
                sb.AppendLine("    /// <param name=\"" + ParamName(p).TrimStart('@') + "\">The text for <c>{" + p + "}</c>.</param>");
            }

            if (key.Placeholders.Count > 0)
            {
                sb.AppendLine("    /// <returns>The string with the placeholders filled.</returns>");
            }

            var cases = new List<string>();
            for (var c = 0; c < perCulture.Count; c++)
            {
                if (perCulture[c].TryGetValue(key.Name, out var parts))
                {
                    cases.Add((c + 1).ToString(CultureInfo.InvariantCulture) + " => " + Expression(parts));
                }
            }

            var neutralExpr = Expression(key.Neutral);
            var body = cases.Count == 0 ? neutralExpr : "_i switch { " + string.Join(", ", cases) + ", _ => " + neutralExpr + " }";
            if (key.Placeholders.Count == 0)
            {
                sb.AppendLine("    public string " + key.Member + " => " + body + ";");
            }
            else
            {
                sb.AppendLine("    public string " + key.Member + "(" + string.Join(", ", parameters) + ") => " + body + ";");
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    // A template is a list of parts: literal text, or a placeholder written as "\u0001name".
    private static string Expression(List<string> parts)
    {
        if (parts.Count == 0)
        {
            return "\"\"";
        }

        var pieces = parts.Select(p => p.Length > 0 && p[0] == '\u0001' ? ParamName(p.Substring(1)) : Lit(p)).ToList();
        return pieces.Count == 1 ? pieces[0] : "string.Concat(" + string.Join(", ", pieces) + ")";
    }

    private static string ParamName(string placeholder)
    {
        var name = char.ToLowerInvariant(placeholder[0]) + placeholder.Substring(1);
        return SyntaxFacts.IsKeyword(name) ? "@" + name : name;
    }

    private static bool TryTemplate(string text, List<string> parts, List<string> placeholders, out string problem)
    {
        problem = "";
        var literal = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
            {
                literal.Append('{');
                i++;
            }
            else if (c == '}' && i + 1 < text.Length && text[i + 1] == '}')
            {
                literal.Append('}');
                i++;
            }
            else if (c == '{')
            {
                var end = text.IndexOf('}', i + 1);
                if (end < 0)
                {
                    problem = "has a '{' that is never closed";
                    return false;
                }

                var name = text.Substring(i + 1, end - i - 1);
                if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_') || !name.All(ch => char.IsLetterOrDigit(ch) || ch == '_') || !SyntaxFacts.IsValidIdentifier(name))
                {
                    problem = "has the placeholder '{" + name + "}', which is not a name";
                    return false;
                }

                if (literal.Length > 0)
                {
                    parts.Add(literal.ToString());
                    literal.Clear();
                }

                parts.Add("\u0001" + name);
                if (!placeholders.Contains(name))
                {
                    placeholders.Add(name);
                }

                i = end;
            }
            else if (c == '}')
            {
                problem = "has a '}' with no '{' before it";
                return false;
            }
            else
            {
                literal.Append(c);
            }
        }

        if (literal.Length > 0)
        {
            parts.Add(literal.ToString());
        }

        return true;
    }

    private static string MemberName(string key)
    {
        var sb = new StringBuilder();
        var upper = true;
        foreach (var c in key)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }
            else if (c is '.' or '_' or '-' or ' ')
            {
                upper = true;
            }
            else
            {
                return "";
            }
        }

        return sb.ToString();
    }

    private static string XmlText(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\u0001", "").Replace("\r", " ").Replace("\n", " ");

    private static string Lit(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20 || c > 0x7e)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    private static DiagnosticDescriptor Rule(string id, string message, DiagnosticSeverity severity) =>
        new DiagnosticDescriptor { Id = id, Message = message, Severity = severity };

    private static string FileLocation(string path) => path;

    // A flat JSON object whose values are all strings: the only shape a strings file has.
    private static List<KeyValuePair<string, string>>? Parse(SourceFile file, Sink spc)
    {
        var p = new Reader(file.Text);
        var result = new List<KeyValuePair<string, string>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? error = null;
        p.SkipSpace();
        if (!p.Take('{'))
        {
            error = "must be a JSON object: { \"key\": \"text\" }";
        }
        else
        {
            p.SkipSpace();
            if (!p.Take('}'))
            {
                while (true)
                {
                    p.SkipSpace();
                    if (!p.ReadString(out var key, out error))
                    {
                        error ??= "expected a quoted key";
                        break;
                    }

                    p.SkipSpace();
                    if (!p.Take(':'))
                    {
                        error = "expected ':' after the key '" + key + "'";
                        break;
                    }

                    p.SkipSpace();
                    if (!p.ReadString(out var value, out error))
                    {
                        error ??= "the value of '" + key + "' must be a string";
                        break;
                    }

                    if (!seen.Add(key))
                    {
                        error = "the key '" + key + "' appears twice";
                        break;
                    }

                    result.Add(new KeyValuePair<string, string>(key, value));
                    p.SkipSpace();
                    if (p.Take(','))
                    {
                        continue;
                    }

                    if (!p.Take('}'))
                    {
                        error = "expected ',' or '}'";
                    }

                    break;
                }
            }

            if (error is null)
            {
                p.SkipSpace();
                if (!p.AtEnd)
                {
                    error = "unexpected text after the closing '}'";
                }
            }
        }

        if (error is null)
        {
            return result;
        }

        spc.ReportDiagnostic(Diagnostic.Create(Rule("OAL0005", "{0}: {1} (line {2}). A strings file is one JSON object whose values are all strings.", DiagnosticSeverity.Error), FileLocation(file.Path), System.IO.Path.GetFileName(file.Path), error, p.Line));
        return null;
    }

    private sealed class Reader
    {
        private readonly string _s;
        private int _i;

        public Reader(string s)
        {
            _s = s.Length > 0 && s[0] == '\uFEFF' ? s.Substring(1) : s;
        }

        public bool AtEnd => _i >= _s.Length;

        public int Line => 1 + _s.Take(Math.Min(_i, _s.Length)).Count(c => c == '\n');

        public void SkipSpace()
        {
            while (_i < _s.Length && (_s[_i] == ' ' || _s[_i] == '\t' || _s[_i] == '\r' || _s[_i] == '\n'))
            {
                _i++;
            }
        }

        public bool Take(char c)
        {
            if (_i < _s.Length && _s[_i] == c)
            {
                _i++;
                return true;
            }

            return false;
        }

        public bool ReadString(out string value, out string? error)
        {
            value = "";
            error = null;
            if (!Take('"'))
            {
                return false;
            }

            var sb = new StringBuilder();
            while (_i < _s.Length)
            {
                var c = _s[_i++];
                if (c == '"')
                {
                    value = sb.ToString();
                    return true;
                }

                if (c < 0x20)
                {
                    error = "a string has a raw line break or control character; write \\n";
                    return false;
                }

                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (_i >= _s.Length)
                {
                    break;
                }

                var e = _s[_i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (_i + 4 > _s.Length || !int.TryParse(_s.Substring(_i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                        {
                            error = "a \\u escape needs four hex digits";
                            return false;
                        }

                        sb.Append((char)code);
                        _i += 4;
                        break;
                    default:
                        error = "unknown escape \\" + e;
                        return false;
                }
            }

            error = "a string is not closed";
            return false;
        }
    }
}
