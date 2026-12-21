using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using FileCompressor.Core;

namespace FileCompressor.App;

public partial class MainWindow : Window
{
    private static readonly long[] UnitFactors = [1, 1024, 1048576, 1073741824];
    private readonly ObservableCollection<FileRow> rows = [];
    private Settings settings;
    private CancellationTokenSource? cancellation;
    private bool syncing = true;
    private int unit = 2;
    private double percent = 25;
    private int quality = 82;
    private string[] formats = ["original"];
    private string category = "";
    private CompressionRequest advanced = new("");
    private CompressionMode Current => (CompressionMode)Mode.SelectedIndex;
    private string Format => FormatChoice.SelectedIndex >= 0 ? formats[FormatChoice.SelectedIndex] : "original";
    private bool Combined => Current == CompressionMode.Size && Scope.SelectedIndex == 1 && rows.Count > 1;
    private bool Busy => cancellation != null;
    private static Visibility ShowIf(bool ok) => ok ? Visibility.Visible : Visibility.Collapsed;
    private string[] UnitNames => Ru ? ["Б", "КБ", "МБ", "ГБ"] : ["B", "KB", "MB", "GB"];
    private bool Ru { get; set; }
    private CultureInfo NumberCulture => CultureInfo.GetCultureInfo(Ru ? "ru-RU" : "en-US");
    private string T(string ru, string en) => Ru ? ru : en;

    internal MainWindow(string[] args, Settings preferences, bool ru)
    {
        settings = preferences;
        Ru = ru;
        InitializeComponent();
        FileList.ItemsSource = rows;
        Localize();
        syncing = false;
        Configure();
        Closing += ClosingWindow;
        Loaded += async (_, _) =>
        {
            AddButton.Focus();
            try
            {
                bool run = false;
                List<string> paths = [];
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--selection": paths.AddRange(ReadSelection(args[++i])); break;
                        case "--preset": SetReduction(settings.Presets[int.Parse(args[++i], CultureInfo.InvariantCulture)]); run = true; break;
                        case "--target": Mode.SelectedIndex = 1; SetBytes(long.Parse(args[++i], CultureInfo.InvariantCulture)); run = true; break;
                        case "--maximum": Mode.SelectedIndex = 3; run = true; break;
                        case "--lossless": Mode.SelectedIndex = 4; run = true; break;
                        case "--settings": OpenSettings(this, new()); break;
                        default: if (!args[i].StartsWith("--")) paths.Add(args[i]); break;
                    }
                }
                if (paths.Count > 0) await AddPaths(paths);
                if (run && rows.Count > 0) await Run();
            }
            catch (Exception) { Stage.Text = T("Не удалось открыть список. Выберите файлы снова.", "Could not load the selection. Select the files again."); }
        };
    }

    private static string[] ReadSelection(string value)
    {
        string path = Path.GetFullPath(value);
        string name = Path.GetFileNameWithoutExtension(path);
        if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
            || !name.StartsWith("FileCompressor-", StringComparison.Ordinal) || !Guid.TryParseExact(name[15..], "B", out _)
            || Path.GetExtension(path) != ".txt" || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.DeleteOnClose);
        if (stream.Length > 16 << 20) throw new InvalidDataException();
        using var reader = new StreamReader(stream, Encoding.Unicode);
        return reader.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private void Localize()
    {
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(NumberCulture.Name);
        int mode = Math.Max(0, Mode.SelectedIndex), scope = Math.Max(0, Scope.SelectedIndex);
        SettingsButton.Content = T("Настройки…", "Settings…");
        AddButton.Content = T("Добавить файлы…", "Add files…");
        FolderButton.Content = T("Добавить папку…", "Add folder…");
        RemoveButton.Content = T("Убрать", "Remove");
        RemoveButton.ToolTip = T("Убрать из списка (Del)", "Remove from list (Del)");
        ShowButton.Content = T("Показать в папке", "Show in folder");
        OpenButton.Content = T("Открыть", "Open");
        StartButton.Content = T("Сжать", "Compress");
        CancelButton.Content = T("Отмена", "Cancel");
        RetryButton.Content = T("Повторить", "Retry");
        AdvancedButton.Content = T("Дополнительно…", "Advanced…");
        ModeLabel.Content = T("Режим", "Mode");
        Mode.ItemsSource = new[] { T("Уменьшить на", "Reduce by"), T("Задать размер", "Target size"), T("Качество", "Quality"),
            T("Максимальное сжатие", "Maximum compression"), T("Без потерь", "Lossless") };
        Mode.SelectedIndex = mode;
        FormatLabel.Content = T("Формат результата", "Output format");
        ProfileLabel.Content = T("Профиль", "Profile");
        Profile.ItemsSource = new[] { T("Быстро", "Fast"), T("Сбалансированный", "Balanced"), T("Лучшее качество", "Best quality") };
        Profile.SelectedIndex = (int)settings.Profile;
        NameColumn.Header = T("Файл", "File");
        OriginalColumn.Header = T("Исходный", "Original");
        TargetColumn.Header = T("Цель", "Target");
        ActualColumn.Header = T("Результат", "Actual");
        SavingsColumn.Header = T("Экономия", "Saved");
        StatusColumn.Header = T("Состояние", "Status");
        EmptyMessage.Text = T("Перетащите файлы или папки сюда", "Drop files or folders here");
        Scope.ItemsSource = new[] { T("На каждый файл", "Per file"), T("На все файлы", "Combined budget") };
        Scope.SelectedIndex = scope;
        Units.ItemsSource = UnitNames;
        Units.SelectedIndex = unit;
        TargetInput.ToolTip = T("1 КБ = 1024 Б", "1 KB = 1024 B");
        AutomationProperties.SetName(Units, T("Единица размера", "Size unit"));
        AutomationProperties.SetName(TargetInput, T("Целевой размер", "Target size"));
        AutomationProperties.SetName(Scope, T("Распределение размера", "Budget allocation"));
        AutomationProperties.SetName(FileList, T("Файлы и результаты", "Files and results"));
        ReloadFormats();
    }

    private static string Kind(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".tiff" or ".tif" or ".bmp" or ".gif" or ".avif" or ".webp" => "image",
        ".mp4" or ".mkv" or ".mov" or ".webm" or ".avi" => "video",
        ".mp3" or ".aac" or ".m4a" or ".opus" or ".ogg" or ".flac" or ".wav" => "audio",
        ".pdf" => "pdf",
        ".zip" or ".docx" or ".docm" or ".xlsx" or ".xlsm" or ".pptx" or ".pptm" or ".odt" or ".ods" or ".odp" => "zip",
        _ => "other"
    };

    private void ReloadFormats()
    {
        bool before = syncing;
        syncing = true;
        string previous = Format;
        string[] types = rows.Select(r => Kind(r.Path)).Distinct().Take(2).ToArray();
        string next = types.Length == 1 ? types[0] : "";
        if (category != next) { advanced = new(""); previous = "original"; }
        category = next;
        formats = category switch
        {
            "video" => ["original", "mp4", "mkv", "mov", "webm", "7z"],
            "audio" => ["original", "mp3", "m4a", "aac", "opus", "ogg", "flac", "wav", "7z"],
            "image" => rows.Any(x => Path.GetExtension(x.Path).ToLowerInvariant() is ".avif" or ".webp")
                ? ["original", "png", "webp", "avif", "7z"]
                : ["original", "jpg", "png", "tiff", "webp", "avif", "7z"],
            _ => ["original", "7z"]
        };
        FormatChoice.ItemsSource = formats.Select(x => x switch
        {
            "original" => T("Сохранить формат", "Keep format"),
            "7z" => T("Архив 7z", "7z archive"),
            _ => x.ToUpperInvariant()
        }).ToArray();
        FormatChoice.SelectedIndex = Math.Max(0, Array.IndexOf(formats, previous));
        syncing = before;
    }

    private void Configure()
    {
        if (syncing) return;
        syncing = true;
        bool bySize = Current == CompressionMode.Size, byQuality = Current == CompressionMode.Quality;
        PercentControls.Visibility = ShowIf(Current == CompressionMode.Percent || byQuality);
        SizeControls.Visibility = ShowIf(bySize);
        PercentSign.Visibility = ShowIf(!byQuality);
        ModeNote.Visibility = ShowIf(Current is CompressionMode.Maximum or CompressionMode.Lossless);
        ModeNote.Text = Current == CompressionMode.Lossless
            ? T("Только обратимые операции. Для любых файлов можно выбрать архив 7z.", "Only reversible operations. Select a 7z archive for arbitrary files.")
            : T("Наименьший размер. Качество изображения и звука может заметно снизиться.", "Smallest size. Picture and audio quality may drop significantly.");
        string name = byQuality ? T("Качество от 1 до 100", "Quality from 1 to 100") : T("Уменьшение в процентах", "Reduction in percent");
        AutomationProperties.SetName(PercentInput, name);
        AutomationProperties.SetName(ReductionSlider, name);
        ReductionSlider.Minimum = byQuality ? 1 : .01;
        ReductionSlider.Maximum = byQuality ? 100 : 99.99;
        ReductionSlider.Value = byQuality ? quality : percent;
        PercentInput.Text = ReductionSlider.Value.ToString("0.##", NumberCulture);
        PresetButtons.Children.Clear();
        if (Current == CompressionMode.Percent)
            foreach (var value in settings.Presets) Preset($"−{value}%", () => SetReduction(value));
        if (bySize)
            foreach (long value in settings.FixedSizes) Preset(FormatSize(value), () => SetBytes(value));
        if (byQuality)
            foreach (int value in new[] { 50, 75, 90, 100 }) Preset(value.ToString(), () => SetReduction(value));
        Scope.IsEnabled = rows.Count > 1;
        Warning.Text = Format == "7z" ? T("Для каждого файла создаётся отдельный архив без потерь.", "Creates one lossless archive per file.") :
            Format != "original" ? T("При смене формата могут измениться качество и метаданные.", "Conversion may change quality and metadata.") :
            rows.Any(r => Kind(r.Path) == "other") ? T("Для неподдерживаемых файлов выберите «Архив 7z».", "Choose a 7z archive for unsupported files.") :
            Combined ? T("Общий лимит распределяется пропорционально исходным размерам.", "The budget is divided in proportion to original sizes.") :
            advanced.OptimizeImages ? T("Встроенные изображения PDF будут сжаты с потерями.", "Embedded PDF images will use lossy compression.") :
            Current != CompressionMode.Lossless && rows.Any(r => Kind(r.Path) is "video" or "audio" or "image") ?
            T("Качество может снизиться. Оригиналы сохраняются.", "Quality may decrease. Originals are kept.") : "";
        Warning.Visibility = ShowIf(Warning.Text.Length > 0);
        syncing = false;
        UpdatePreview();
    }

    private void Preset(string title, Action use)
    {
        var button = new Button { Content = title, MinWidth = 56, MaxWidth = 104, ToolTip = title, Margin = new Thickness(8, 0, 0, 0) };
        button.Click += (_, _) => use();
        PresetButtons.Children.Add(button);
    }
    private string FormatSize(long bytes)
    {
        int scale = bytes >= UnitFactors[3] ? 3 : bytes >= UnitFactors[2] ? 2 : bytes >= UnitFactors[1] ? 1 : 0;
        return $"{(bytes / (decimal)UnitFactors[scale]).ToString("0.##", NumberCulture)} {UnitNames[scale]}";
    }

    private bool TryTarget(out long bytes)
    {
        bytes = 0;
        if (!decimal.TryParse(TargetInput.Text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite, NumberCulture, out decimal amount) || amount <= 0 ||
            amount > long.MaxValue / (decimal)UnitFactors[unit])
            return false;

        decimal value = decimal.Round(amount * UnitFactors[unit], 0, MidpointRounding.AwayFromZero);
        if (value < 1 || value > long.MaxValue) return false;
        bytes = (long)value;
        return true;
    }

    private bool TryReduction(out double percent) =>
        double.TryParse(PercentInput.Text, NumberStyles.Float, NumberCulture, out percent) &&
        (Current == CompressionMode.Quality ? percent is >= 1 and <= 100 && percent == Math.Round(percent) : percent is >= .01 and <= 99.99);

    private string InUnits(long bytes) =>
        (bytes / (decimal)UnitFactors[unit]).ToString(unit switch
        {
            1 => "0.####",
            2 => "0.#######",
            3 => "0.##########",
            _ => "0"
        }, NumberCulture);


    private void SetReduction(double value)
    {
        syncing = true;
        if (Current == CompressionMode.Quality) quality = (int)Math.Round(value);
        else percent = Math.Round(value, 2);
        ReductionSlider.Value = Current == CompressionMode.Quality ? quality : percent;
        PercentInput.Text = ReductionSlider.Value.ToString("0.##", NumberCulture);
        syncing = false;
        UpdatePreview();
    }

    private void SetBytes(long bytes)
    {
        unit = Array.FindLastIndex(UnitFactors, x => bytes % x == 0);
        syncing = true;
        Units.SelectedIndex = unit;
        TargetInput.Text = InUnits(bytes);
        syncing = false;
        UpdatePreview();
    }

    private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!syncing) SetReduction(e.NewValue);
    }

    private void PercentChanged(object sender, TextChangedEventArgs e)
    {
        if (syncing) return;
        if (TryReduction(out double value))
        {
            if (Current == CompressionMode.Quality) quality = (int)value;
            else percent = value;
            syncing = true;
            ReductionSlider.Value = value;
            syncing = false;
        }
        UpdatePreview();
    }

    private void TargetChanged(object sender, RoutedEventArgs e)
    {
        if (!syncing) { if (sender == Scope) Configure(); else UpdatePreview(); }
    }
    private void UnitsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || Units.SelectedIndex < 0) return;
        unit = Units.SelectedIndex;
        UpdatePreview();
    }
    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!syncing) { advanced = new(""); Configure(); }
    }
    private void FormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncing) return;
        advanced = new("");
        if (Format == "7z" && Current == CompressionMode.Quality) Mode.SelectedIndex = 4;
        Configure();
    }
    private void ProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncing) return;
        settings.Profile = (ProcessingProfile)Profile.SelectedIndex;
        SavePreferences();
    }
    private void SavePreferences()
    {
        try { settings.Save(); }
        catch (Exception) { Stage.Text = T("Настройки не сохранены", "Could not save settings"); }
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(settings, Ru) { Owner = this, Icon = Icon, Language = Language };
        if (dialog.ShowDialog() != true) return;
        bool hadTarget = TryTarget(out long bytes);
        settings = Settings.Load();
        Ru = App.ApplyLanguage(settings);
        syncing = true;
        Localize();
        if (hadTarget) TargetInput.Text = InUnits(bytes);
        syncing = false;
        Stage.Text = "";
        Configure();
    }

    private void Advanced(object sender, RoutedEventArgs e)
    {
        var dialog = new AdvancedWindow(settings, advanced, Ru, Format == "7z" ? "7z" : category, Current,
            Format == "original" ? rows.Select(r => Path.GetExtension(r.Path).TrimStart('.').ToLowerInvariant()).Distinct().Take(2).ToArray() : [Format])
            { Owner = this, Icon = Icon, Language = Language };
        if (dialog.ShowDialog() != true) return;
        advanced = dialog.Request;
        SavePreferences();
        Configure();
    }
}
