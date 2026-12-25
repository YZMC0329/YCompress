using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace YCompress.Services;

public sealed class ProcessResult
{
    public int ExitCode { get; init; }
    public string StdOut { get; init; } = "";
    public string StdErr { get; init; } = "";
    public bool Canceled { get; init; }
}

public static class ProcessRunner
{
    private static readonly Regex PercentRegex = new(@"(\d{1,3})%", RegexOptions.Compiled);

    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory,
        Action<string>? onOutputLine,
        Action<string>? onErrorLine,
        Action<int>? onPercent,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
            psi.WorkingDirectory = workingDirectory;

        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        if (!process.Start())
            throw new InvalidOperationException($"无法启动进程：{fileName}");

        // 关闭标准输入，避免 7-Zip 在缺少密码时等待交互输入而卡住
        try { process.StandardInput.Close(); } catch { }

        var stdoutTask = PumpAsync(process.StandardOutput, stdout, true, onOutputLine, onPercent, cancellationToken);
        var stderrTask = PumpAsync(process.StandardError, stderr, false, onErrorLine, null, cancellationToken);

        bool canceled = false;
        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    canceled = true;
                    process.Kill(true);
                }
            }
            catch
            {
                // ignore
            }
        });

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
            try { process.Kill(true); } catch { }
            try { await process.WaitForExitAsync().ConfigureAwait(false); } catch { }
        }

        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);

        return new ProcessResult
        {
            ExitCode = canceled ? -1 : process.ExitCode,
            StdOut = stdout.ToString(),
            StdErr = stderr.ToString(),
            Canceled = canceled || cancellationToken.IsCancellationRequested
        };
    }

    private static async Task PumpAsync(
        StreamReader reader,
        StringBuilder capture,
        bool parseProgress,
        Action<string>? onLine,
        Action<int>? onPercent,
        CancellationToken cancellationToken)
    {
        var buffer = new char[2048];
        var lineBuffer = new StringBuilder();
        int lastPercent = -1;

        while (true)
        {
            int read;
            try
            {
                read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            if (read <= 0) break;

            var chunk = new string(buffer, 0, read);
            if (parseProgress)
            {
                // 进度输出使用单独的副本处理回车，不能改写捕获的列表文本（CRLF 必须保留）
                var progressText = chunk.Replace("\b", " ").Replace("\r", "\n");
                foreach (Match match in PercentRegex.Matches(progressText))
                {
                    if (int.TryParse(match.Groups[1].Value, out var p))
                        lastPercent = Math.Clamp(p, 0, 100);
                }
                if (lastPercent >= 0)
                    onPercent?.Invoke(lastPercent);
            }

            var clean = chunk.Replace("\b", "");
            capture.Append(clean);
            lineBuffer.Append(clean);

            while (true)
            {
                var text = lineBuffer.ToString();
                int idx = text.IndexOf('\n');
                if (idx < 0) break;
                var line = text[..idx].TrimEnd('\r');
                lineBuffer.Remove(0, idx + 1);
                if (onLine != null && line.Length > 0)
                    onLine(line);
            }
        }

        if (lineBuffer.Length > 0 && onLine != null)
        {
            var last = lineBuffer.ToString().TrimEnd('\r', '\n');
            if (last.Length > 0) onLine(last);
        }
    }
}
