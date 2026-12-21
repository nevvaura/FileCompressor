namespace FileCompressor.Core;

public record BatchUpdate(int Index, EngineProgress? Progress = null, CompressionResult? Result = null);

public static class Batch
{
    // Reserve a byte per item first. Cumulative rounding assigns the entire remainder deterministically.
    public static long[] Allocate(IReadOnlyList<long> lengths, long total)
    {
        if (lengths.Count == 0 || total < lengths.Count || lengths.Any(n => n < 0))
            throw new ArgumentException("Budget must allow at least one byte per file.");
        decimal sum = lengths.Sum(n => (decimal)n), cumulative = 0;
        bool empty = sum == 0;
        if (empty) sum = lengths.Count;
        long[] budgets = new long[lengths.Count];
        long assigned = 0;
        for (int i = 0; i < lengths.Count; i++)
        {
            cumulative += empty ? 1 : lengths[i];
            long next = (long)(cumulative / sum * (total - lengths.Count));
            budgets[i] = 1 + next - assigned;
            assigned = next;
        }
        return budgets;
    }

    private sealed class Forward(int index, IProgress<BatchUpdate> sink) : IProgress<EngineProgress>
    {
        public void Report(EngineProgress value) => sink.Report(new(index, value));
    }

    public static async Task<CompressionResult[]> Run(IReadOnlyList<CompressionRequest> requests,
        IProgress<BatchUpdate>? progress = null, CancellationToken token = default)
    {
        var results = new CompressionResult[requests.Count];
        if (requests.Count == 0) return results;
        var memory = GC.GetGCMemoryInfo();
        long free = Math.Max(0, memory.TotalAvailableMemoryBytes - memory.MemoryLoadBytes);
        int cpu = CompressionEngine.CpuBudget;
        int slots = Math.Min(requests.Count, Math.Min(Math.Clamp(cpu / 3, 1, 3), (int)Math.Clamp(free >> 31, 1, 3)));
        // Limit competing readers on the same disk. Give a lone job the entire CPU budget.
        int streams = 3;
        foreach (var item in requests)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var file = new FileInfo(item.Input);
                if (file.Exists && file.Length > (128L << 20)) { streams = 2; break; }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { /* Report per file below. */ }
        }
        slots = Math.Min(slots, streams);
        int threads = Math.Max(1, cpu / slots);
        var options = new ParallelOptions { MaxDegreeOfParallelism = slots, CancellationToken = token };
        await Parallel.ForEachAsync(Enumerable.Range(0, requests.Count), options, async (i, ct) =>
        {
            var request = requests[i] with { Threads = threads };
            try
            {
                results[i] = await new CompressionEngine().Compress(request, progress == null ? null : new Forward(i, progress), ct);
            }
            catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
            {
                long length = 0;
                try { length = new FileInfo(request.Input).Length; } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
                string status = e switch
                {
                    FileNotFoundException => "Missing",
                    DirectoryNotFoundException => "Folder",
                    UnauthorizedAccessException => "Denied",
                    NotSupportedException => "Unsupported",
                    ArgumentException => "Invalid",
                    TimeoutException => "Timeout",
                    _ => "Error"
                };
                results[i] = new(request.Input, null, "", length, request.TargetBytes, length, false, status,
                    e.Message[..Math.Min(2048, e.Message.Length)]);
            }
            progress?.Report(new(i, Result: results[i]));
        });
        return results;
    }

    public static bool Failed(CompressionResult result) => result.Output == null && result.Status != "NoGain";
}
