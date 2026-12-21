namespace FileCompressor.Core;

// Keep machine-readable status codes and encoder names stable. Translate on display so
// existing rows can change language without rerunning jobs or exposing tool stderr.
public static class ResultText
{
    public static CompressionResult ForReport(CompressionResult result, bool ru) =>
        Batch.Failed(result) ? result with { Detail = Failure(result, ru) } : result;

    public static string Failure(CompressionResult result, bool ru)
    {
        string T(string russian, string english) => ru ? russian : english;
        return result.Status switch
        {
            "Missing" when result.Detail.StartsWith("Missing local tool:", StringComparison.Ordinal) =>
                T("Компонент сжатия не найден. Повторите установку FileCompressor.",
                    "A compression tool is missing. Reinstall FileCompressor."),
            "Missing" => T("Файл не найден. Добавьте его заново.", "File missing. Add the file again."),
            "Folder" => T("Выберите существующую папку в дополнительных параметрах.", "Choose an existing output folder in Advanced."),
            "Denied" => T("Нет доступа. Проверьте разрешения на файл и папку.", "Check read and write permissions for the file and output folder."),
            "Invalid" => T("Проверьте параметры сжатия и повторите.", "Check the compression settings and retry."),
            "Timeout" => T("Превышено время обработки. Попробуйте быстрый профиль.", "Timed out. Try the Fast profile."),
            "Unsupported" => result.Detail switch
            {
                "Signed or encrypted package." or "Signed PDF." or "Encrypted PDF." =>
                    T("Подпись или шифрование. Для сохранения файла целиком выберите архив 7z.", "Signed or encrypted. Choose 7z to keep the entire file."),
                "JPEG cannot preserve transparency." or "Choose PNG to preserve the alpha channel." =>
                    T("Для сохранения прозрачности выберите PNG или архив 7z.", "Choose PNG or a 7z archive to preserve transparency."),
                "Animated images require archival preservation." or "Animated or multipage image." or
                    "Complex image metadata or animation." or "Multiple image streams." =>
                    T("Для сохранения всех кадров, страниц и метаданных выберите архив 7z.", "Choose 7z to preserve all frames, pages and metadata."),
                "Keep PNG format to preserve EXIF metadata." or "Keep the image format to preserve orientation." or
                    "WebP metadata requires archival preservation." =>
                    T("Для сохранения метаданных оставьте исходный формат или выберите архив 7z.", "Keep the original format or choose 7z to preserve metadata."),
                "ZIP entry limit exceeded." or "ZIP expanded size exceeds 16 GiB." =>
                    T("Архив превышает лимит числа файлов или размера распакованных данных.", "The archive exceeds the entry count or expanded size limit."),
                "Image dimensions exceed the decode budget." or "Unsupported video dimensions." =>
                    T("Разрешение слишком велико или не поддерживается.", "The resolution is too high or unsupported."),
                "Incompatible video codec and container." or "Incompatible audio codec and container." =>
                    T("Кодек несовместим с форматом. Выберите другой кодек или «Авто».", "Incompatible codec and format. Choose another codec or Auto."),
                "Opus output uses 48 kHz." => T("Для Opus укажите частоту 48 000 Гц.", "Set the Opus sample rate to 48,000 Hz."),
                "HDR, interlaced video, alpha or unsupported color format. Use lossless mode." =>
                    T("Этому видео нужен режим «Без потерь» или архив 7z.", "Choose Lossless or a 7z archive for this video."),
                "Unexpected or unsupported media streams. Use lossless archiving." =>
                    T("Чтобы сохранить все потоки, выберите архив 7z.", "Choose a 7z archive to keep all streams."),
                _ => T("Формат или свойства файла несовместимы с режимом. Выберите другой формат или архив 7z.",
                    "Incompatible file or mode. Choose a different format or a 7z archive.")
            },
            _ => T("Не удалось обработать файл. Проверьте формат, доступ и свободное место.",
                "Could not process the file. Check the format, permissions and disk space.")
        };
    }

    public static string Tooltip(CompressionResult result, string detail, bool ru)
    {
        if (Batch.Failed(result)) return detail + Environment.NewLine + result.Input;
        string module = result.Detail switch
        {
            "Lossless ZIP / Office" => ru ? "ZIP / Office без потерь" : "Lossless ZIP / Office",
            "qpdf lossless" => ru ? "qpdf без потерь" : "qpdf lossless",
            "7-Zip lossless (.7z)" => ru ? "7-Zip без потерь (.7z)" : "7-Zip lossless (.7z)",
            "Windows Imaging Component" => "WIC",
            "FFmpeg (copy)" => ru ? "FFmpeg без перекодирования" : "FFmpeg stream copy",
            _ => result.Detail // Program, codec and format identifiers.
        };
        return detail + Environment.NewLine + module;
    }
}
