using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace OneApp.Core.Tasks;

/// <summary>The build step behind <c>OneAppStrings</c> items: reads the strings files and writes one typed source file per base name.</summary>
public sealed class GenerateStrings : Task
{
    /// <summary>The strings files (<c>Strings.json</c>, <c>Strings.ar.json</c>, ...).</summary>
    [Required]
    public ITaskItem[] Files { get; set; } = Array.Empty<ITaskItem>();

    /// <summary>The namespace of the generated classes: the project's root namespace.</summary>
    public string RootNamespace { get; set; } = "";

    /// <summary>The culture of the files with no culture in their name.</summary>
    public string NeutralCulture { get; set; } = "en";

    /// <summary>The folder the generated files go to.</summary>
    [Required]
    public string OutputDirectory { get; set; } = "";

    /// <summary>The generated files, to add to the compilation.</summary>
    [Output]
    public ITaskItem[] GeneratedFiles { get; set; } = Array.Empty<ITaskItem>();

    /// <inheritdoc />
    public override bool Execute()
    {
        var files = new List<StringsCompiler.SourceFile>();
        foreach (var item in Files)
        {
            var path = item.GetMetadata("FullPath");
            try
            {
                files.Add(new StringsCompiler.SourceFile(path, File.ReadAllText(path, Encoding.UTF8)));
            }
            catch (IOException ex)
            {
                Log.LogError(null, "OAL0005", null, path, 0, 0, 0, 0, "The strings file could not be read: " + ex.Message);
            }
        }

        var result = StringsCompiler.Compile(files, RootNamespace, NeutralCulture);
        foreach (var p in result.Problems)
        {
            if (p.Severity == StringsCompiler.DiagnosticSeverity.Error)
            {
                Log.LogError(null, p.Id, null, p.File, p.Line, 0, 0, 0, p.Message);
            }
            else
            {
                Log.LogWarning(null, p.Id, null, p.File, p.Line, 0, 0, 0, p.Message);
            }
        }

        if (Log.HasLoggedErrors || result.HasErrors)
        {
            return false;
        }

        Directory.CreateDirectory(OutputDirectory);
        var written = new List<ITaskItem>();
        foreach (var source in result.Sources)
        {
            var path = Path.Combine(OutputDirectory, source.Key);
            // Writing only a changed file keeps the compile step from re-running when the strings did not change.
            if (!File.Exists(path) || File.ReadAllText(path, Encoding.UTF8) != source.Value)
            {
                File.WriteAllText(path, source.Value, new UTF8Encoding(false));
            }

            written.Add(new TaskItem(path));
        }

        GeneratedFiles = written.ToArray();
        return true;
    }
}
