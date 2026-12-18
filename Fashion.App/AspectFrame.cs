using Avalonia;
using Avalonia.Controls;

namespace Fashion.App;

public sealed class AspectFrame : Decorator
{
    public double AspectRatio { get; set; } = 0.75;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsInfinity(availableSize.Width))
            return base.MeasureOverride(availableSize);

        var size = new Size(availableSize.Width,
            Math.Min(availableSize.Height, availableSize.Width / AspectRatio));
        Child?.Measure(size);
        return size;
    }
}
