using System.Diagnostics;
using System.Text;

namespace ITDeviceReporting.Security;

public readonly record struct ProcessRunResult(bool Succeeded, int ExitCode, string StdOut, string StdErr, bool TimedOut);

/// <summary>
/// Safe external process runner that validates executables against protected Windows directories,
/// reads stdout/stderr asynchronously BEFORE waiting for exit (preventing pipe deadlocks and hung timeouts),
/// and forcefully terminates hung process trees on timeout.
/// </summary>
public static class SafeProcessRunner
{
    public static ProcessRunResult TryRunProtectedExecutable(
        string executablePath,
        IReadOnlyList<string> arguments,
        int timeoutMs = 3000)
    {
        if (!PathSecurity.IsTrustedProtectedExecutable(executablePath))
        {
            return new ProcessRunResult(false, -1, string.Empty, string.Empty, false);
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            foreach (string arg in arguments)
            {
                psi.ArgumentList.Add(arg);
            }

            using Process? process = Process.Start(psi);
            if (process is null)
            {
                return new ProcessRunResult(false, -1, string.Empty, string.Empty, false);
            }

            // Start draining BOTH stdout and stderr BEFORE WaitForExit to prevent buffer deadlocks and hung timeouts
            Task<string> stdOutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stdErrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(Math.Max(250, timeoutMs)))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best-effort cleanup if process already exited
                }

                try
                {
                    Task.WhenAll(stdOutTask, stdErrTask).Wait(300);
                }
                catch
                {
                    // Ignore canceled pipe reads after kill
                }

                return new ProcessRunResult(false, -1, string.Empty, string.Empty, true);
            }

            // Ensure async stream readers flush remaining buffered bytes after process exit
            Task.WhenAll(stdOutTask, stdErrTask).Wait(1000);
            string stdout = stdOutTask.IsCompletedSuccessfully ? stdOutTask.Result : string.Empty;
            string stderr = stdErrTask.IsCompletedSuccessfully ? stdErrTask.Result : string.Empty;
            int exitCode = process.ExitCode;

            return new ProcessRunResult(exitCode == 0, exitCode, stdout, stderr, false);
        }
        catch
        {
            return new ProcessRunResult(false, -1, string.Empty, string.Empty, false);
        }
    }

    /// <summary>
    /// Quotes a single command-line argument according to Win32 CommandLineToArgvW rules,
    /// properly doubling backslashes preceding quotes or the closing quote (e.g., C:\IT Reports\ -> "C:\IT Reports\\").
    /// </summary>
    public static string EscapeWindowsArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg))
        {
            return "\"\"";
        }

        bool needsQuotes = false;
        foreach (char c in arg)
        {
            if (char.IsWhiteSpace(c) || c == '"')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
        {
            return arg;
        }

        var sb = new StringBuilder(arg.Length + 8);
        sb.Append('"');

        int backslashCount = 0;
        foreach (char c in arg)
        {
            if (c == '\\')
            {
                backslashCount++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashCount * 2 + 1);
                sb.Append('"');
                backslashCount = 0;
            }
            else
            {
                if (backslashCount > 0)
                {
                    sb.Append('\\', backslashCount);
                    backslashCount = 0;
                }

                sb.Append(c);
            }
        }

        if (backslashCount > 0)
        {
            sb.Append('\\', backslashCount * 2);
        }

        sb.Append('"');
        return sb.ToString();
    }
}
