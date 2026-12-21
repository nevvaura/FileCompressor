using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FileCompressor.Core;

namespace FileCompressor.App;

internal partial class SettingsWindow : Window
{
    private static readonly string[] Languages = ["system", "ru", "en"];
    private static readonly string[] Themes = ["system", "light", "dark"];
    private static readonly string[] Encoders = ["auto", "software", "h264_nvenc", "h264_amf", "h264_qsv"];
    private readonly List<TextBox> presetInputs = [];
    private readonly ThemeMode originalTheme;
    private readonly bool ru;
    private readonly Settings previous;
    private readonly List<(TextBox Value, ComboBox Unit)> fixedInputs = [];
    private readonly long[] factors = [1, 1024, 1048576, 1073741824];

    public SettingsWindow(Settings settings, bool ru)
    {
        this.ru = ru;
        previous = settings;
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        originalTheme = Application.Current.ThemeMode;
        InitializeComponent();

        Title = T("Настройки", "Settings");
        LanguageLabel.Content = T("Язык", "Language");
        LanguageChoice.ItemsSource = new[] { T("Как в Windows", "System default"), "Русский", "English" };
        LanguageChoice.SelectedIndex = Array.IndexOf(Languages, settings.Language);
        ThemeLabel.Content = T("Оформление", "Appearance");
        ThemeChoice.ItemsSource = new[] { T("Как в Windows", "Windows default"), T("Светлое", "Light"), T("Тёмное", "Dark") };
        ThemeChoice.SelectedIndex = Array.IndexOf(Themes, settings.Theme);
        EncoderLabel.Content = T("Видеокодер", "Video encoder");
        EncoderChoice.ItemsSource = new[] { T("Автоматически", "Automatic"), T("Процессор (CPU)", "Processor (CPU)"), "NVIDIA NVENC", "AMD AMF", "Intel Quick Sync" };
        EncoderChoice.SelectedIndex = Array.IndexOf(Encoders, settings.Encoder);
        EncoderChoice.ToolTip = T("Если аппаратное кодирование недоступно, используется процессор", "Uses the CPU if hardware encoding is unavailable");

        PresetsTitle.Text = T("Пресеты сжатия", "Compression presets");
        PresetOrderHeader.Text = T("Порядок в меню", "Menu order");
        PresetValueHeader.Text = T("Снижение, %", "Reduction, %");
        for (int i = 0; i < settings.Presets.Length; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var input = new TextBox
            {
                Width = 92, MinHeight = 32, TextAlignment = TextAlignment.Right,
                MaxLength = 2, Text = settings.Presets[i].ToString(CultureInfo.InvariantCulture)
            };
            AutomationProperties.SetName(input, T($"Пресет {i + 1}, снижение в процентах", $"Preset {i + 1}, reduction in percent"));
            DockPanel.SetDock(input, Dock.Right);
            row.Children.Add(input);
            row.Children.Add(new TextBlock { Text = T($"Пресет {i + 1}", $"Preset {i + 1}"), VerticalAlignment = VerticalAlignment.Center });
            PresetEditor.Children.Add(row);
            presetInputs.Add(input);
        }

        PresetEditor.Children.Add(new TextBlock { Text = T("Размер на файл", "Size per file"), Margin = new Thickness(0,8,0,4) });
        for (int i = 0; i < settings.FixedSizes.Length; i++)
        {
            long bytes = settings.FixedSizes[i];
            var row = new DockPanel { Margin = new Thickness(0,0,0,4) };
            var unit = new ComboBox { Width = 84, ItemsSource = ru ? new[] {"Б","КБ","МБ","ГБ"} : new[] {"B","KB","MB","GB"},
                SelectedIndex = Array.FindLastIndex(factors, x => bytes % x == 0) };
            var input = new TextBox { Width = 140, Margin = new Thickness(0,0,8,0), TextAlignment = TextAlignment.Right,
                Text = (bytes / factors[unit.SelectedIndex]).ToString(CultureInfo.InvariantCulture) };
            string label = T($"Размер {i + 1}", $"Size {i + 1}");
            AutomationProperties.SetName(input, label);
            AutomationProperties.SetName(unit, label + T(", единица", ", unit"));
            DockPanel.SetDock(input, Dock.Right);
            DockPanel.SetDock(unit, Dock.Right);
            row.Children.Add(unit);
            row.Children.Add(input);
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            PresetEditor.Children.Add(row);
            fixedInputs.Add((input, unit));
        }

        SaveButton.Content = T("Сохранить", "Save");
        CancelButton.Content = T("Отмена", "Cancel");
        Closed += (_, _) => { if (DialogResult != true) Application.Current.ThemeMode = originalTheme; };
    }

    private string T(string russian, string english) => ru ? russian : english;

    private void PreviewTheme(object sender, SelectionChangedEventArgs e)
    {
        Application.Current.ThemeMode = ThemeChoice.SelectedIndex switch
        {
            1 => ThemeMode.Light,
            2 => ThemeMode.Dark,
            _ => ThemeMode.System
        };
    }

    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        var values = new int[presetInputs.Count];
        for (int i = 0; i < values.Length; i++)
        {
            if (int.TryParse(presetInputs[i].Text, out values[i]) && values[i] is >= 1 and <= 99) continue;
            ShowError(T("Введите целое число от 1 до 99", "Enter a whole number from 1 to 99"));
            presetInputs[i].Focus();
            presetInputs[i].SelectAll();
            return;
        }

        var sizes = new long[fixedInputs.Count];
        for (int i = 0; i < sizes.Length; i++)
        {
            var (value, unit) = fixedInputs[i];
            long factor = factors[unit.SelectedIndex];
            if (!decimal.TryParse(value.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                || amount > long.MaxValue / (decimal)factor || amount * factor < 1)
            {
                ShowError(T("Укажите размер не менее одного байта", "Enter a size of at least one byte"));
                value.Focus();
                return;
            }
            sizes[i] = (long)decimal.Round(amount * factor);
        }

        try
        {
            new Settings
            {
                Language = Languages[LanguageChoice.SelectedIndex], Theme = Themes[ThemeChoice.SelectedIndex],
                Encoder = Encoders[EncoderChoice.SelectedIndex], Presets = values, FixedSizes = sizes,
                Profile = previous.Profile, OutputFolder = previous.OutputFolder, Suffix = previous.Suffix
            }.Save();
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            ShowError(T("Не удалось сохранить настройки", "Could not save settings"));
        }
    }

    private void ShowError(string message)
    {
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = Visibility.Visible;
    }
}
