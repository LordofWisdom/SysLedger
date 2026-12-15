using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Generates print-ready A4 PDF reports directly from the application's offline HTML output
/// using locally installed Microsoft Edge or Google Chrome in sandboxed headless mode.
/// Enforces protected executable paths (no user-writable binaries), keeps browser sandbox enabled
/// (never passes --no-sandbox), and adds --do-not-de-elevate + --edge-skip-compat-layer-relaunch
/// for elevated Windows sessions.
/// </summary>
public sealed partial class PdfReportGenerator : IReportGenerator
{
    private readonly HtmlReportGenerator _htmlGenerator;

    public PdfReportGenerator(HtmlReportGenerator? htmlGenerator = null)
    {
        _htmlGenerator = htmlGenerator ?? new HtmlReportGenerator();
    }

    public string Extension => ".pdf";

    public static IReadOnlyList<string> FindBrowserExecutables()
    {
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        string[] candidates =
        [
            Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe")
        ];

        var found = new List<string>(2);
        foreach (string path in candidates)
        {
            if (PathSecurity.IsTrustedProtectedExecutable(path) &&
                !found.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                found.Add(path);
            }
        }

        return found;
    }

    public static string? FindBrowserExecutable()
    {
        IReadOnlyList<string> all = FindBrowserExecutables();
        return all.Count > 0 ? all[0] : null;
    }

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        IReadOnlyList<string> browsers = FindBrowserExecutables();
        if (browsers.Count == 0)
        {
            throw new FileNotFoundException("No compatible local Chromium/Edge engine was found in protected system directories.");
        }

        string html = _htmlGenerator.BuildHtml(report, loc);
        using var tempHtml = new SafeTempFile(".html");
        File.WriteAllText(tempHtml.FilePath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Exception? lastError = null;
        foreach (string browser in browsers)
        {
            try
            {
                return ConvertHtmlFileToPdf(browser, tempHtml.FilePath, outputFilePath);
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        throw lastError ?? new InvalidOperationException("PDF rendering failed across all detected local browsers.");
    }

    public static string ConvertHtmlFileToPdf(string browserExecutable, string htmlFilePath, string outputPdfPath)
    {
        if (!PathSecurity.IsTrustedProtectedExecutable(browserExecutable))
        {
            throw new UnauthorizedAccessException("PDF browser executable must reside inside a protected Program Files directory.");
        }

        string dir = Path.GetDirectoryName(outputPdfPath) ?? throw new ArgumentException("Invalid PDF output path.", nameof(outputPdfPath));
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        if (TryRunBrowserPrintToPdf(browserExecutable, htmlFilePath, outputPdfPath, dir, out string err))
        {
            return outputPdfPath;
        }

        throw new InvalidOperationException(
            string.IsNullOrWhiteSpace(err)
                ? "PDF output file was not produced or failed header verification."
                : $"PDF output file was not produced ({err}).");
    }

    private static bool TryRunBrowserPrintToPdf(
        string browserExecutable,
        string htmlFilePath,
        string outputPdfPath,
        string outputDir,
        out string errorSummary)
    {
        errorSummary = string.Empty;
        string tempPdf = Path.Combine(outputDir, $".{Path.GetFileName(outputPdfPath)}.{Guid.NewGuid():N}.tmp.pdf");
        string tempProfile = Path.Combine(Path.GetTempPath(), "ITR_PdfProfile_" + Guid.NewGuid().ToString("N"));
        string fileUri = new Uri(Path.GetFullPath(htmlFilePath)).AbsoluteUri;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = browserExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            // Keep Chromium sandbox fully enabled; pass both Edge de-elevation flags for elevated Windows sessions
            psi.ArgumentList.Add("--headless=new");
            psi.ArgumentList.Add("--disable-gpu");
            psi.ArgumentList.Add("--disable-extensions");
            psi.ArgumentList.Add("--disable-sync");
            psi.ArgumentList.Add("--no-first-run");
            psi.ArgumentList.Add("--no-default-browser-check");
            psi.ArgumentList.Add("--do-not-de-elevate");
            psi.ArgumentList.Add("--edge-skip-compat-layer-relaunch");
            psi.ArgumentList.Add("--allow-file-access-from-files");
            psi.ArgumentList.Add("--no-pdf-header-footer");
            psi.ArgumentList.Add($"--user-data-dir={tempProfile}");
            psi.ArgumentList.Add($"--print-to-pdf={tempPdf}");
            psi.ArgumentList.Add(fileUri);

            using Process? proc = Process.Start(psi);
            if (proc is null)
            {
                errorSummary = "Process could not start";
                return false;
            }

            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync();

            if (!proc.WaitForExit(30_000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* Best effort */ }
                errorSummary = "Timed out after 30s";
                return false;
            }

            // If enterprise policy forced child relaunch, allow brief flush window
            if (!IsValidPdfFile(tempPdf))
            {
                for (int i = 0; i < 16; i++)
                {
                    Thread.Sleep(250);
                    if (IsValidPdfFile(tempPdf)) break;
                }
            }

            if (!IsValidPdfFile(tempPdf))
            {
                string stderr = string.Empty;
                try
                {
                    Task.WaitAll([stdoutTask, stderrTask], 1000);
                    stderr = stderrTask.IsCompletedSuccessfully ? stderrTask.Result : string.Empty;
                }
                catch { /* ignore */ }

                string firstLine = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                if (firstLine.Length > 140) firstLine = firstLine[..140];
                errorSummary = string.IsNullOrWhiteSpace(firstLine) ? $"ExitCode={proc.ExitCode}" : $"ExitCode={proc.ExitCode}; {firstLine}";
                return false;
            }

            File.Move(tempPdf, outputPdfPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            errorSummary = ex.Message;
            return false;
        }
        finally
        {
            if (File.Exists(tempPdf))
            {
                try { File.Delete(tempPdf); } catch { /* Best effort */ }
            }

            if (Directory.Exists(tempProfile))
            {
                try { Directory.Delete(tempProfile, recursive: true); } catch { /* Best effort */ }
            }
        }
    }

    public static bool IsValidPdfFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            var fi = new FileInfo(filePath);
            if (fi.Length < 100) return false;
            byte[] header = new byte[5];
            using FileStream fs = File.OpenRead(filePath);
            int read = fs.Read(header, 0, 5);
            return read == 5 && Encoding.ASCII.GetString(header) == "%PDF-";
        }
        catch
        {
            return false;
        }
    }

    public static int CountPdfPages(string pdfFilePath)
    {
        if (!IsValidPdfFile(pdfFilePath)) return 0;
        string raw = Encoding.Latin1.GetString(File.ReadAllBytes(pdfFilePath));
        return PdfPageRegex().Count(raw);
    }

    [GeneratedRegex(@"/Type\s*/Page\b(?!\s*s)")]
    private static partial Regex PdfPageRegex();
}
