using System.Diagnostics;
using Xunit;

namespace OneApp.Tests;

/// <summary>Poppler's command line tools, used to read exported PDFs back independently of the code that wrote them.</summary>
internal static class PdfTools
{
    public static string OutDir { get { Directory.CreateDirectory(Dir); return Dir; } }

    private static string Dir => Environment.GetEnvironmentVariable("ONEAPP_TEST_OUT") is { Length: > 0 } d ? d : Path.Combine(Path.GetTempPath(), "oneapp-pdf-tests");

    /// <summary>Writes the bytes to a file (named for the test) and returns its path.</summary>
    public static string Save(byte[] pdf, string name)
    {
        Directory.CreateDirectory(Dir);
        var path = Path.Combine(Dir, name + ".pdf");
        File.WriteAllBytes(path, pdf);
        return path;
    }

    private static string Run(string tool, params string[] args)
    {
        var info = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args)
        {
            info.ArgumentList.Add(a);
        }

        Process process;
        try
        {
            process = Process.Start(info)!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip(tool + " (poppler) is not installed here");
            return "";
        }

        using (process)
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, tool + " failed: " + error.Result);
            return output.Result;
        }
    }

    /// <summary>The text of the whole file in reading order.</summary>
    public static string Text(byte[] pdf, string name = "text")
    {
        var path = Save(pdf, name);
        return Run("pdftotext", "-layout", path, "-");
    }

    /// <summary>The text of one page (1-based).</summary>
    public static string PageText(byte[] pdf, int page, string name = "text")
    {
        var path = Save(pdf, name);
        return Run("pdftotext", "-layout", "-f", page.ToString(), "-l", page.ToString(), path, "-");
    }

    /// <summary>The value of a <c>pdfinfo</c> field, such as Pages or Tagged.</summary>
    public static string Info(byte[] pdf, string field, string name = "info")
    {
        var path = Save(pdf, name);
        foreach (var line in Run("pdfinfo", path).Split('\n'))
        {
            if (line.StartsWith(field + ":", StringComparison.Ordinal))
            {
                return line[(field.Length + 1)..].Trim();
            }
        }

        return "";
    }

    /// <summary>Renders one page to a PNG at 96 dpi (one pixel per CSS pixel) and returns its path.</summary>
    public static string Render(byte[] pdf, int page, string name)
    {
        var path = Save(pdf, name);
        var prefix = Path.Combine(Dir, name);
        Run("pdftoppm", "-png", "-r", "96", "-singlefile", "-f", page.ToString(), "-l", page.ToString(), path, prefix);
        return prefix + ".png";
    }
}
