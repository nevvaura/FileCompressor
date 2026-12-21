using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FileCompressor.Core;
using Microsoft.Win32;

namespace FileCompressor.App;

internal sealed class AdvancedWindow : Window
{
    public CompressionRequest Request { get; private set; }

    public AdvancedWindow(Settings settings, CompressionRequest request, bool ru, string type, CompressionMode mode, string[] formats)
    {
        Request = request;
        string T(string russian, string english) => ru ? russian : english;
        Title = T("Дополнительные параметры", "Advanced options");
        Width = 504;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        error.SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
        List<Func<CompressionRequest, CompressionRequest>> changes = [];
        void Row(string label, Control input)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            input.Width = 208;
            input.MinHeight = 32;
            AutomationProperties.SetName(input, label);
            DockPanel.SetDock(input, Dock.Right);
            row.Children.Add(input);
            row.Children.Add(new Label { Content = label, Target = input, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0) });
            stack.Children.Add(row);
        }
        void Choice(string label, string current, string[] values, Func<CompressionRequest, string, CompressionRequest> apply)
        {
            var box = new ComboBox { ItemsSource = values.Select(v => v == "auto" ? T("Авто", "Auto") : v.ToUpperInvariant()).ToArray(),
                SelectedIndex = Math.Max(0, Array.IndexOf(values, current)) };
            Row(label, box);
            changes.Add(r => apply(r, values[box.SelectedIndex]));
        }
        void Number(string label, int initial, int min, int max, Func<CompressionRequest, int, CompressionRequest> apply)
        {
            var box = new TextBox { Text = initial == 0 ? "" : initial.ToString(), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = T($"Введите число от {min} до {max} или оставьте поле пустым.",
                    $"Enter a number from {min} to {max} or leave the field blank.") };
            Row(label, box);
            changes.Add(r =>
            {
                if (string.IsNullOrWhiteSpace(box.Text)) return apply(r, 0);
                if (int.TryParse(box.Text, out int n) && n >= min && n <= max) return apply(r, n);
                box.Focus();
                throw new ArgumentException(T($"{label}. Введите число от {min} до {max}.",
                    $"{label}. Enter a number from {min} to {max}."));
            });
        }

        bool video = type == "video", audio = type == "audio";
        string format = formats.Length == 1 ? formats[0] : "";
        if (mode != CompressionMode.Lossless)
        {
            if (video || type == "image")
                Number(T("Макс. высота, пикс.", "Max height, px"), request.MaxHeight, 2, 16384, (r, n) => r with { MaxHeight = n });
            if (video)
            {
                if (format != "" && format != "avi")
                    Choice(T("Видеокодек", "Video codec"), request.VideoCodec, format switch
                    {
                        "webm" => ["auto", "vp9"], "mkv" => ["auto", "h264", "hevc", "vp9"], _ => ["auto", "h264", "hevc"]
                    }, (r, x) => r with { VideoCodec = x });
                Number(T("Макс. кадров/с", "Max frame rate, fps"), request.FrameRate, 1, 480, (r, n) => r with { FrameRate = n });
                if (mode != CompressionMode.Quality)
                    Number(T("Видео, кбит/с", "Video, kbps"), request.VideoKbps, 32, 500000, (r, n) => r with { VideoKbps = n });
            }
            if (audio || video)
            {
                string[] codecs = format switch
                {
                    "mkv" => ["auto", "aac", "opus", "mp3", "flac", "vorbis"], "ogg" or "webm" => ["auto", "opus", "vorbis"],
                    "mp4" or "mov" or "m4a" or "aac" => ["auto", "aac"], "opus" => ["auto", "opus"],
                    "mp3" or "avi" => ["auto", "mp3"], "wav" => ["auto", "pcm"], "flac" => ["auto", "flac"], _ => []
                };
                if (codecs.Length > 0) Choice(T("Аудиокодек", "Audio codec"), request.AudioCodec, codecs, (r, x) => r with { AudioCodec = x });
                if (format is not ("wav" or "flac") && (video || mode != CompressionMode.Quality))
                    Number(T("Звук, кбит/с", "Audio, kbps"), request.AudioKbps, 8, 512, (r, n) => r with { AudioKbps = n });
                Number(T("Частота звука, Гц", "Sample rate, Hz"), request.SampleRate, 8000, 384000, (r, n) => r with { SampleRate = n });
                Number(T("Каналы", "Channels"), request.Channels, 1, 8, (r, n) => r with { Channels = n });
            }
            if (type == "pdf")
            {
                var jpeg = new CheckBox { Content = T("Сжать изображения PDF с потерями (JPEG)", "Allow lossy JPEG compression of PDF images"),
                    IsChecked = request.OptimizeImages, Margin = new Thickness(0,0,0,8) };
                stack.Children.Add(jpeg);
                changes.Add(r => r with { OptimizeImages = jpeg.IsChecked == true });
                if (mode != CompressionMode.Quality)
                    Number(T("Качество JPEG", "JPEG quality"), request.Quality, 1, 100, (r, n) => r with { Quality = n == 0 ? 82 : n });
            }
        }
        if (type is "zip" or "7z" && mode != CompressionMode.Maximum)
            Choice(T("Уровень сжатия", "Compression level"), request.ArchiveLevel == 0 ? "auto" : request.ArchiveLevel.ToString(),
                ["auto", "1", "5", "9"], (r, x) => r with { ArchiveLevel = x == "auto" ? 0 : int.Parse(x) });
        if (changes.Count > 0)
        {
            if ((video || audio || type == "image") && mode != CompressionMode.Lossless)
                stack.Children.Add(new TextBlock { Text = T("Оставьте поля пустыми для автоматической настройки. Ручные настройки могут снизить качество.",
                    "Leave fields blank for automatic settings. Manual settings can reduce quality."), TextWrapping = TextWrapping.Wrap });
            stack.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 12) });
        }
        var suffix = new TextBox { Text = settings.Suffix, MaxLength = 48, VerticalContentAlignment = VerticalAlignment.Center };
        Row(T("Суффикс имени", "File name suffix"), suffix);
        var folder = new TextBox { Text = settings.OutputFolder, IsReadOnly = true, VerticalContentAlignment = VerticalAlignment.Center };
        var browse = new Button { Content = T("Выбрать…", "Browse…"), Margin = new Thickness(0,0,8,0) };
        var reset = new Button { Content = T("Рядом с оригиналом", "Beside original") };
        string destination = settings.OutputFolder;
        void SetFolder(string value) { destination = value; folder.Text = value.Length == 0 ? reset.Content.ToString() : value; folder.ToolTip = folder.Text; }
        SetFolder(destination);
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = T("Выберите папку результата", "Choose an output folder") };
            try { if (dialog.ShowDialog(this) == true) SetFolder(dialog.FolderName); }
            catch (Exception)
            {
                error.Text = T("Не удалось открыть окно выбора папки.", "Could not open the folder picker.");
                error.Visibility = Visibility.Visible;
            }
        };
        reset.Click += (_, _) => SetFolder("");
        Row(T("Папка результата", "Output folder"), folder);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(browse);
        buttons.Children.Add(reset);
        stack.Children.Add(buttons);
        stack.Children.Add(error);
        stack.Children.Add(new Separator { Margin = new Thickness(0,12,0,12) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(new Button { Content = T("Отмена", "Cancel"), IsCancel = true, MinWidth = 100, Margin = new Thickness(0,0,8,0) });
        var ok = new Button { Content = T("Применить", "Apply"), IsDefault = true, MinWidth = 104 };
        ok.SetResourceReference(StyleProperty, "AccentButtonStyle");
        actions.Children.Add(ok);
        stack.Children.Add(actions);
        ok.Click += (_, _) =>
        {
            try
            {
                if (!Settings.ValidSuffix(suffix.Text)) throw new ArgumentException(T("Исправьте суффикс имени", "Enter a valid file name suffix"));
                Request = changes.Aggregate(new CompressionRequest(""), (r, apply) => apply(r));
                settings.OutputFolder = destination;
                settings.Suffix = suffix.Text;
                DialogResult = true;
            }
            catch (ArgumentException ex) { error.Text = ex.Message; error.Visibility = Visibility.Visible; }
        };
    }
}
