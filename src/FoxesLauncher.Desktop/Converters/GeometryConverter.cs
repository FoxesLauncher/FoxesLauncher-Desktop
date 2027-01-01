using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace FoxesLauncher.Desktop.Converters;

/// <summary>
/// 将 SVG 路径字符串转换为 Avalonia 几何图形。放在视图层转换，使 ViewModel 可在没有 Avalonia 平台的单元测试中构造。
/// </summary>
public sealed class GeometryConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string data || string.IsNullOrWhiteSpace(data))
            return null;

        return StreamGeometry.Parse(data);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("几何图形只用于单向展示。");
}
