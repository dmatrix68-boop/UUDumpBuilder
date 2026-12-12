using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Pipeline;
using Wpf.Ui.Controls;

namespace UUDumpBuilder.App;

public sealed class LogLevelToBrushConverter : IValueConverter
{
    private static readonly Brush Debug = Freeze(0x80, 0x86, 0x8E);
    private static readonly Brush Info = Freeze(0xD4, 0xD8, 0xDE);
    private static readonly Brush Success = Freeze(0x6C, 0xCB, 0x5F);
    private static readonly Brush Warning = Freeze(0xFC, 0xC8, 0x4A);
    private static readonly Brush Error = Freeze(0xFF, 0x6B, 0x6B);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        LogLevel.Debug => Debug,
        LogLevel.Success => Success,
        LogLevel.Warning => Warning,
        LogLevel.Error => Error,
        _ => Info,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

    internal static Brush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class StepStateToSymbolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        StepState.Running => SymbolRegular.ArrowSync24,
        StepState.Completed => SymbolRegular.CheckmarkCircle24,
        StepState.Failed => SymbolRegular.ErrorCircle24,
        StepState.Canceled => SymbolRegular.DismissCircle24,
        StepState.Skipped => SymbolRegular.ArrowForward24,
        _ => SymbolRegular.Circle24,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class StepStateToBrushConverter : IValueConverter
{
    private static readonly Brush Pending = LogLevelToBrushConverter.Freeze(0x80, 0x86, 0x8E);
    private static readonly Brush Running = LogLevelToBrushConverter.Freeze(0x4C, 0xC2, 0xFF);
    private static readonly Brush Done = LogLevelToBrushConverter.Freeze(0x6C, 0xCB, 0x5F);
    private static readonly Brush Failed = LogLevelToBrushConverter.Freeze(0xFF, 0x6B, 0x6B);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        StepState.Running => Running,
        StepState.Completed => Done,
        StepState.Failed or StepState.Canceled => Failed,
        _ => Pending,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True, wenn beide Werte dasselbe Objekt sind (für die Hervorhebung der gewählten Version).</summary>
public sealed class ReferenceEqualsConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is not null && ReferenceEquals(values[0], values[1]);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? false : Binding.DoNothing;
}

/// <summary>PageIndex → Sichtbarkeit; Parameter ist der Index der Seite.</summary>
public sealed class IndexToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int i && int.TryParse(parameter as string, out var p) && i == p ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>PageIndex → Button-Darstellung (aktive Seite = Primary).</summary>
public sealed class IndexToAppearanceConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int i && int.TryParse(parameter as string, out var p) && i == p ? ControlAppearance.Primary : ControlAppearance.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
