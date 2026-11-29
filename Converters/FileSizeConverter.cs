using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace PasswordVault.Converters;

// Byte count -> "12 KB" / "3.4 MB" for document rows and totals.
public class FileSizeConverter : IValueConverter
{
    public static readonly FileSizeConverter Instance = new();

    public static string Format(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long bytes ? Format(bytes) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
