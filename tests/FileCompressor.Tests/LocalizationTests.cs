using System.Text.Json;
using FileCompressor.Core;

internal static class LocalizationTests
{
    public static void Run(Action<bool, string> check)
    {
        var defaults = new Settings();
        check(defaults.Language == "system" && defaults.Theme == "system"
            && defaults.UsesRussian(true) && !defaults.UsesRussian(false), "New profiles follow Windows language and theme");

        foreach (string choice in new[] { "system", "en", "ru" })
        {
            var saved = JsonSerializer.Deserialize<Settings>($"{{\"Language\":\"{choice}\"}}")!;
            saved.Validate();
            var reopened = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(saved))!;
            check(reopened.Theme == "system" && reopened.Language == choice && reopened.UsesRussian(true) == (choice != "en")
                && reopened.UsesRussian(false) == (choice == "ru"), $"Language {choice} persists and respects Windows fallback");
        }

        foreach (string theme in new[] { "system", "light", "dark" })
        {
            var saved = JsonSerializer.Deserialize<Settings>($"{{\"Theme\":\"{theme}\"}}")!;
            saved.Validate();
            var reopened = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(saved))!;
            check(reopened.Theme == theme && reopened.Language == "system", $"Theme {theme} persists without pinning language");
        }

        static bool Cyrillic(string s) => s.Any(c => c is >= '\u0400' and <= '\u04ff');
        foreach (string status in new[] { "Missing", "Denied", "Unsupported", "Invalid", "Folder", "Timeout", "Error" })
        {
            var failure = new CompressionResult("sample.bin", null, "", 100, 50, 100, false, status, "Raw exception / исключение");
            var en = ResultText.ForReport(failure, false);
            var ru = ResultText.ForReport(failure, true);
            check(en.Status == status && ru.Status == status && !Cyrillic(en.Detail) && Cyrillic(ru.Detail)
                && !ResultText.Tooltip(failure, en.Detail, false).Contains("Raw")
                && !ResultText.Tooltip(failure, ru.Detail, true).Contains("Raw"), $"Localized {status} without raw diagnostics");
        }
        var success = new CompressionResult("sample.zip", "out.zip", ".zip", 100, 50, 40, true, "TargetMet", "Lossless ZIP / Office");
        check(ResultText.Tooltip(success, "out.zip", true).Contains("без потерь")
            && ResultText.Tooltip(success, "out.zip", false).Contains("Lossless")
            && ResultText.ForReport(success, true) == success, "Completed rows switch language without changing encoder identifiers");
    }
}
