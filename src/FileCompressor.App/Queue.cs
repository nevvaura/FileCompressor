using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FileCompressor.Core;
using Microsoft.Win32;

namespace FileCompressor.App;

public partial class MainWindow
{
    private string FileCount(int count)
    {
        if (!Ru) return count == 1 ? "1 file" : $"{count} files";
        int last = count % 10, lastTwo = count % 100;
        string word = lastTwo is >= 11 and <= 14 ? "файлов" : last == 1 ? "файл" : last is >= 2 and <= 4 ? "файла" : "файлов";
        return $"{count} {word}";
    }


    private async Task AddPaths(IEnumerable<string> paths)
    {
        if (Busy) return;
        using var source = new CancellationTokenSource();
        cancellation = source;
        SetBusy(true);
        Stage.Text = T("Чтение списка файлов…", "Reading files…");
        int skipped = 0;
        try
        {
            var known = rows.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var additions = await Task.Run(() =>
            {
                List<FileRow> list = [];
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
                foreach (string path in paths)
                {
                    try
                    {
                        foreach (string file in Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", options) : new[] { path })
                        {
                            source.Token.ThrowIfCancellationRequested();
                            if (known.Count >= 50000) throw new InvalidDataException();
                            var item = new FileInfo(file);
                            if (item.Exists && known.Add(item.FullName)) list.Add(new(item.FullName, item.Length));
                            else if (!item.Exists) skipped++;
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { skipped++; }
                }
                return list;
            });
            foreach (var row in additions) rows.Add(row);
            if (rows.Count > 0 && FileList.SelectedIndex < 0) FileList.SelectedIndex = 0;
            Stage.Text = skipped > 0 ? T($"Пропущено файлов и папок: {skipped}", $"Skipped {skipped} files or folders") : "";
            ReloadFormats();
        }
        catch (OperationCanceledException) { Stage.Text = T("Отменено", "Cancelled"); }
        catch (InvalidDataException) { Stage.Text = T("Выберите меньше 50 000 файлов", "Select fewer than 50,000 files"); }
        finally { cancellation = null; SetBusy(false); Configure(); }
    }

    private long?[] Targets(IList<FileRow> files)
    {
        if (Current == CompressionMode.Size && TryTarget(out long bytes))
        {
            if (Combined)
            {
                if (bytes < rows.Count) return new long?[files.Count];
                var shares = Batch.Allocate(rows.Select(r => r.Bytes).ToArray(), bytes);
                var map = rows.Select((row, i) => (row, i)).ToDictionary(x => x.row, x => shares[x.i]);
                return files.Select(row => (long?)map[row]).ToArray();
            }
            return Enumerable.Repeat((long?)bytes, files.Count).ToArray();
        }
        if (Current == CompressionMode.Percent && TryReduction(out double value))
            return files.Select(row => (long?)Sizes.Target(row.Bytes, new(row.Path, value))).ToArray();
        return new long?[files.Count];
    }

    private void UpdatePreview()
    {
        if (syncing || Busy) return;
        int count = rows.Count;
        SourceLabel.Text = count == 0 ? "" : $"{FileCount(count)}  ·  {FormatSize(rows.Sum(row => row.Bytes))}";
        EmptyMessage.Visibility = ShowIf(count == 0);
        var targets = Targets(rows);
        StartButton.IsEnabled = count > 0 && (Current switch
        {
            CompressionMode.Percent or CompressionMode.Size => targets[0].HasValue,
            CompressionMode.Quality => TryReduction(out _) && Format != "7z",
            _ => true
        });
        if (count > 0 && !StartButton.IsEnabled)
            Stage.Text = Current == CompressionMode.Size ? T("Введите хотя бы один байт на файл", "Allow at least one byte per file") :
                Current == CompressionMode.Quality ? T("Укажите качество от 1 до 100 для формата с потерями", "Enter a quality from 1 to 100 for a lossy format") :
                T("Укажите процент больше 0 и меньше 100", "Enter a percentage above 0 and below 100");
        else if (rows.All(r => r.Result == null && !r.Cancelled) && Stage.Text.Length > 0 && !Stage.Text.Contains("Skipped") && !Stage.Text.Contains("Пропущено")) Stage.Text = "";
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            row.TargetBytes = targets[i];
            Render(row);
        }
        RefreshActions();
    }

    private void Render(FileRow row)
    {
        var result = row.Result;
        string status = result?.Status switch
        {
            "TargetMet" => T("Цель достигнута", "Target met"),
            "Maximum" or "Quality" or "Lossless" => T("Сжато", "Compressed"),
            "BestEffort" => T("Выше цели", "Above target"),
            "NoGain" => T("Без уменьшения", "No reduction"),
            "Unsupported" => T("Не поддерживается", "Unsupported"),
            null => row.Cancelled ? T("Отменено", "Cancelled") : row.Activity,
            _ => T("Ошибка", "Error")
        };
        string detail = result?.Status switch
        {
            "NoGain" => T("Размер не уменьшился. Сохранён только оригинал.", "No smaller result. Only the original was kept."),
            _ when result != null && Batch.Failed(result) => ResultText.Failure(result, Ru),
            "BestEffort" when result.Detail.Contains("lossless", StringComparison.OrdinalIgnoreCase) =>
                T("Дальнейшее сжатие без потерь недоступно. ", "Lossless compression reached its limit. ") + result.Output,
            "BestEffort" => T("Достигнут предел выбранных настроек. ", "Limit of current settings reached. ") + result.Output,
            _ => result?.Output ?? row.Path
        };
        long? desired = result == null ? row.TargetBytes : result.TargetBytes;
        bool saved = result?.Output != null;
        row.Original = FormatSize(result is { OriginalBytes: > 0 } ? result.OriginalBytes : row.Bytes);
        row.Target = desired is long bytes ? FormatSize(bytes) : "-";
        row.Actual = saved ? FormatSize(result!.ActualBytes) : "-";
        row.Savings = saved ? (1 - (double)result!.ActualBytes / result.OriginalBytes).ToString("0.#%", NumberCulture) : "-";
        row.Status = status;
        row.Detail = detail;
        row.Tooltip = result == null ? row.Path : ResultText.Tooltip(result, detail, Ru);
        row.Refresh();
    }

    private async void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = T("Выберите файлы", "Select files"),
            Filter = T("Все файлы (*.*)|*.*", "All files (*.*)|*.*") };
        try { if (dialog.ShowDialog(this) == true) await AddPaths(dialog.FileNames); }
        catch (Exception) { Stage.Text = T("Не удалось открыть файлы. Проверьте доступ.", "Could not open the files. Check permissions."); }
    }

    private async void AddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Multiselect = true, Title = T("Включая вложенные папки", "Include subfolders") };
        try { if (dialog.ShowDialog(this) == true) await AddPaths(dialog.FolderNames); }
        catch (Exception) { Stage.Text = T("Не удалось открыть папки. Проверьте доступ.", "Could not open the folders. Check permissions."); }
    }

    private void RemoveSelected(object sender, RoutedEventArgs e)
    {
        if (Busy) return;
        foreach (var row in FileList.SelectedItems.Cast<FileRow>().ToArray()) rows.Remove(row);
        ReloadFormats();
        Stage.Text = "";
        Configure();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (Busy && e.Key == Key.Escape) RequestCancellation();
        else if (!Busy && e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) AddFiles(sender, e);
        else if (!Busy && e.Key == Key.Delete && FileList.IsKeyboardFocusWithin) RemoveSelected(sender, e);
        else if (!Busy && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && StartButton.IsEnabled) StartClicked(sender, e);
        else return;
        e.Handled = true;
    }

    private async void FilesDropped(object sender, DragEventArgs e)
    {
        if (!Busy && e.Data.GetData(DataFormats.FileDrop) is string[] paths) await AddPaths(paths);
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshActions();
    private void RefreshActions()
    {
        RemoveButton.IsEnabled = FileList.SelectedItems.Count > 0;
        var selected = FileList.SelectedItem as FileRow;
        ResultActions.Visibility = ShowIf(selected?.Result?.Output != null);
        RetryButton.Visibility = ShowIf(!Busy && rows.Any(x => x.Retry));
    }

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bind, out IntPtr pidl, uint attributes, IntPtr result);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenFolderAndSelectItems(IntPtr pidl, uint count, IntPtr children, uint flags);

    private void OpenOutput(object sender, RoutedEventArgs e) => Access(false);
    private void ShowFolder(object sender, RoutedEventArgs e) => Access(true);
    private void Access(bool folder)
    {
        if (FileList.SelectedItem is not FileRow { Result.Output: string path }) return;
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException();
            if (folder)
            {
                // Passing a full item PIDL and zero children asks Explorer to select that exact file.
                Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out var item, 0, IntPtr.Zero));
                try { Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0)); }
                finally { Marshal.FreeCoTaskMem(item); }
            }
            else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" })?.Dispose();
        }
        catch (Exception) { Stage.Text = T("Не удалось открыть результат. Проверьте путь.", "Could not open the result. Check the path."); }
    }

    private async void StartClicked(object sender, RoutedEventArgs e) => await Run();
    private async void RetryClicked(object sender, RoutedEventArgs e) => await Run(true);
    private void CancelClicked(object sender, RoutedEventArgs e) => RequestCancellation();

    private void RequestCancellation()
    {
        cancellation?.Cancel();
        CancelButton.IsEnabled = false;
        Stage.Text = T("Отмена…", "Cancelling…");
    }
    private void ClosingWindow(object? sender, CancelEventArgs e)
    {
        if (!Busy) return;
        e.Cancel = true;
        RequestCancellation();
    }

    private async Task Run(bool retry = false)
    {
        if (Busy || !StartButton.IsEnabled) return;
        var files = rows.Where(r => !retry || r.Retry).ToArray();
        if (files.Length == 0) return;
        var targets = Targets(files);
        using var source = new CancellationTokenSource();
        cancellation = source;
        SetBusy(true);
        var clock = Stopwatch.StartNew();
        string waiting = T("В очереди", "Queued");
        foreach (var row in files)
        {
            row.Cancelled = false;
            row.Result = null;
            row.Activity = waiting;
            Render(row);
        }
        RefreshActions();
        Stage.Text = T("Анализ…", "Analyzing…");
        var fractions = new double[files.Length];
        double total = Math.Max(1, files.Sum(r => (double)Math.Max(1, r.Bytes))), processed = 0;
        int done = 0;
        var updates = new Progress<BatchUpdate>(u =>
        {
            if (cancellation != source) return;
            var row = files[u.Index];
            if (u.Result != null) { row.Result = u.Result; done++; }
            else if (source.IsCancellationRequested || row.Result != null) return;
            double f = u.Result != null ? 1 : Math.Clamp(u.Progress?.Fraction ?? 0, fractions[u.Index], .995);
            processed += Math.Max(1, row.Bytes) * (f - fractions[u.Index]);
            fractions[u.Index] = f;
            row.Activity = u.Progress?.Stage switch
            {
                "Verify" => T("Проверка", "Verifying"),
                string s when s.StartsWith("Analyze") => T("Анализ", "Analyzing"),
                _ => f > 0 ? T("Сжатие ", "Compressing ") + f.ToString("P0", NumberCulture) : T("Сжатие…", "Compressing…")
            };
            Render(row);
            if (u.Result != null && row == FileList.SelectedItem) RefreshActions();
            Progress.Value = processed / total * 100;
            double seconds = clock.Elapsed.TotalSeconds, speed = processed / Math.Max(.001, seconds);
            string eta = seconds >= 3 && processed > .03 * total && processed < .995 * total && (total - processed) / speed >= 1
                ? $"  ·  {FormatSize((long)speed)}/{T("с", "s")}  ·  ≈ {TimeSpan.FromSeconds((total - processed) / speed):hh\\:mm\\:ss}" : "";
            if (!source.IsCancellationRequested)
                Stage.Text = $"{done}/{files.Length}  ·  {Progress.Value:0}%{eta}  ·  {row.Name}";
        });
        try
        {
            var requests = files.Select((row, i) => advanced with
            {
                Input = row.Path, Mode = Current, Profile = settings.Profile, Encoder = settings.Encoder,
                Reduction = percent, TargetBytes = Current == CompressionMode.Size ? targets[i] : null,
                Format = Format, Quality = Current == CompressionMode.Quality ? quality : advanced.Quality,
                Suffix = settings.Suffix, OutputFolder = settings.OutputFolder
            }).ToArray();
            var results = await Batch.Run(requests, updates, source.Token);
            for (int i = 0; i < files.Length; i++) { files[i].Result = results[i]; Render(files[i]); }
            int errors = results.Count(Batch.Failed), saved = results.Count(x => x.Output != null);
            long delta = results.Sum(x => x.OriginalBytes - x.ActualBytes);
            Stage.Text = T($"Сохранено {saved} из {files.Length}  ·  Экономия {FormatSize(delta)}",
                $"Saved {saved} of {files.Length}  ·  {FormatSize(delta)} smaller");
            if (errors > 0) Stage.Text += T($"  ·  Ошибок {errors}", $"  ·  {errors} failed");
            if (Combined && !retry && TryTarget(out long budget))
                Stage.Text += errors == 0 && results.All(x => x.Output != null) && results.Sum(x => x.ActualBytes) <= budget ?
                    T("  ·  Лимит соблюдён", "  ·  Within budget") : T("  ·  Цель не достигнута", "  ·  Budget unmet");
            FileList.SelectedItem = files.FirstOrDefault(r => r.Result?.Output != null) ?? files.FirstOrDefault(r => r.Retry) ?? files[0];
            FileList.ScrollIntoView(FileList.SelectedItem);
        }
        catch (OperationCanceledException)
        {
            foreach (var row in files.Where(r => r.Result == null)) { row.Cancelled = true; Render(row); }
            Stage.Text = T("Сжатие отменено", "Compression cancelled");
        }
        catch (Exception)
        {
            foreach (var row in files.Where(r => r.Result == null)) { row.Activity = ""; Render(row); }
            Stage.Text = T("Проверьте доступ к файлам и повторите.", "Check file access and retry.");
        }
        finally
        {
            cancellation = null;
            SetBusy(false);
            try
            {
                string report = Path.Combine(Settings.Folder, "last-results.json");
                if (rows.Any(row => string.Equals(row.Path, report, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("The report is an input file.");
                Settings.SaveReport(rows.Where(r => r.Result != null).Select(r => ResultText.ForReport(r.Result!, Ru)));
            }
            catch (Exception) { Stage.Text += T("  ·  Отчёт не сохранён", "  ·  Report unavailable"); }
        }
    }

    private void SetBusy(bool busy)
    {
        Toolbar.IsEnabled = Options.IsEnabled = StartButton.IsEnabled = AllowDrop = !busy;
        CancelButton.IsEnabled = busy;
        CancelButton.Visibility = Progress.Visibility = ShowIf(busy);
        Progress.Value = 0;
        RefreshActions();
    }

    private sealed class FileRow(string path, long bytes) : INotifyPropertyChanged
    {
        public string Path { get; } = path;
        public string Name => System.IO.Path.GetFileName(Path);
        public long Bytes { get; } = bytes;
        public CompressionResult? Result { get; set; }
        public bool Cancelled { get; set; }
        public bool Retry => Cancelled || Result != null && Batch.Failed(Result);
        public long? TargetBytes { get; set; }
        public string Original { get; set; } = "";
        public string Target { get; set; } = "";
        public string Actual { get; set; } = "";
        public string Savings { get; set; } = "";
        public string Status { get; set; } = "";
        public string Detail { get; set; } = "";
        public string Tooltip { get; set; } = "";
        public string Activity { get; set; } = "";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
