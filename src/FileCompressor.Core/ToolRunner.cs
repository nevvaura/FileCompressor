using System.Diagnostics;
using System.Text;

namespace FileCompressor.Core;

public static class ToolRunner
{
    private static Process Start(string tool, IEnumerable<string> args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = Find(tool);
        var start = new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (tool is "ffmpeg" or "ffprobe") start.StandardOutputEncoding = start.StandardErrorEncoding = Encoding.UTF8;
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment.Remove("FFREPORT");
        return Process.Start(start) ?? throw new IOException("Cannot start tool.");
    }

    // Closing our kill-on-close job stops the entire tree. Wait for its pipes to drain
    // before the engine tries to remove the candidate, even when the reader was cancelled.
    private static async Task WaitForStop(Process process, params Task[] readers)
    {
        await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        try { await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
    }

    public static async Task<byte[]> HashOutput(string tool, IEnumerable<string> args, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(TimeSpan.FromHours(4));
        using var p = Start(tool, args, linked.Token);
        using var job = ToolJob.Attach(p, tool);
        using var registration = linked.Token.Register(job.Dispose);
        var errors = ReadBounded(p.StandardError, linked.Token);
        try
        {
            byte[] hash = await System.Security.Cryptography.SHA256.HashDataAsync(p.StandardOutput.BaseStream, linked.Token);
            await p.WaitForExitAsync(linked.Token);
            string error = await errors;
            linked.Token.ThrowIfCancellationRequested();
            if (p.ExitCode != 0) throw new IOException($"{tool} verification failed: {error}");
            return hash;
        }
        catch (Exception ex) when (linked.IsCancellationRequested && ex is OperationCanceledException or IOException)
        {
            job.Dispose();
            await WaitForStop(p, errors);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException($"{tool}: verification timeout", ex);
        }
    }

    private static string Find(string tool)
    {
        string directory = tool switch
        {
            "ffmpeg" or "ffprobe" => "ffmpeg",
            "qpdf" => "qpdf",
            "7z" => "7zip",
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };
        string path = Path.Combine(AppContext.BaseDirectory, "tools", directory, tool + ".exe");
        if (!File.Exists(path)) throw new FileNotFoundException($"Missing local tool: {tool}", path);
        return path;
    }
    public static async Task<string> Run(string tool, IEnumerable<string> args, CancellationToken token, TimeSpan? timeout = null, Action<string>? onLine = null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(timeout ?? TimeSpan.FromHours(4));
        using var p = Start(tool, args, linked.Token);
        using var job = ToolJob.Attach(p, tool);
        using var registration = linked.Token.Register(job.Dispose);
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        var stdout = ReadBounded(p.StandardOutput, linked.Token, onLine);
        var stderr = ReadBounded(p.StandardError, linked.Token);
        try
        {
            await p.WaitForExitAsync(linked.Token);
            string output = await stdout;
            string error = await stderr;
            linked.Token.ThrowIfCancellationRequested();
            if (p.ExitCode != 0) throw new IOException($"{tool} ({p.ExitCode}): {error}\n{output}");
            return output;
        }
        catch (Exception ex) when (linked.IsCancellationRequested && ex is OperationCanceledException or IOException)
        {
            job.Dispose();
            await WaitForStop(p, stdout, stderr);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException($"{tool}: time limit exceeded", ex);
        }
    }
    private static async Task<string> ReadBounded(StreamReader reader, CancellationToken token, Action<string>? onLine = null)
    {
        var line = new StringBuilder();
        var text = new StringBuilder(); char[] buffer = new char[4096]; int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (onLine != null)
                for (int i = 0; i < n; i++)
                    if (buffer[i] == 10) { onLine(line.ToString().TrimEnd()); line.Clear(); }
                    else if (line.Length < 4096) line.Append(buffer[i]);
            if (text.Length < 65536) text.Append(buffer, 0, Math.Min(n, 65536 - text.Length)); }
        return text.ToString();
    }
}
