using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Fashion.Core;

namespace Fashion.App;

public partial class ProductTile : UserControl
{
    private static readonly Geometry BookmarkOutline = Geometry.Parse("F0 M0,0 H12 V16 L6,12 L0,16 Z M1.5,1.5 V13 L6,10 L10.5,13 V1.5 Z");
    private static readonly Geometry BookmarkFilled = Geometry.Parse("M0,0 H12 V16 L6,12 L0,16 Z");
    public ProductTile() => InitializeComponent();

    public ProductTile(Product product, Action<Product> open, string? reason, bool saved, Func<Product, bool> toggle) : this()
    {
        Art.Show(product);
        Brand.Text = product.Brand + (product.Demo ? " · ДЕМО" : "");
        NameLine.Text = product.Name;
        Price.Text = Money(product.Price);
        Reason.Text = reason;
        Reason.IsVisible = reason != null;
        AutomationProperties.SetName(Open, product.Brand + " " + product.Name);
        Open.Click += (_, _) => open(product);
        ShowBookmark(saved);
        Bookmark.Click += (_, _) => ShowBookmark(toggle(product));
    }

    private void ShowBookmark(bool saved)
    {
        BookmarkIcon.Data = saved ? BookmarkFilled : BookmarkOutline;
        string label = saved ? "Удалить из избранного" : "Добавить в избранное";
        ToolTip.SetTip(Bookmark, label);
        AutomationProperties.SetName(Bookmark, label + " · " + NameLine.Text);
    }

    public static string Money(decimal? value) => value.HasValue
        ? value.Value.ToString("#,0.##", CultureInfo.GetCultureInfo("ru-RU")) + " ₽" : "Цена не указана";
}
