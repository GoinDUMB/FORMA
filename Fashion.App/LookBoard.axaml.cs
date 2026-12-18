using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Fashion.Core;

namespace Fashion.App;

public partial class LookBoard : UserControl
{
    public LookBoard() => InitializeComponent();

    public LookBoard(Outfit outfit, Action<Product> open) : this()
    {
        bool hasShoes = outfit.Items.Any(p => p.Role == Role.Shoes);
        bool hasLayer = outfit.Items.Any(p => p.Role == Role.Layer);
        bool hasAccessory = outfit.Items.Any(p => p.Role == Role.Accessory);
        if (!hasLayer && !hasAccessory)
            Composition.ColumnDefinitions = new("1.05*,1*");

        foreach (var p in outfit.Items)
        {
            var art = new GarmentView();
            art.Show(p, label: false);
            var button = new Button
            {
                Content = art, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                Margin = p.Role == Role.Accessory ? new Thickness(8, 3) : new Thickness(0)
            };
            button.Classes.Add("tile");
            var (column, row, height) = p.Role switch
            {
                Role.Top => (0, 0, hasShoes ? 1 : 2),
                Role.Shoes => (0, 1, 1),
                Role.Bottom => (1, 0, 2),
                Role.Layer => (2, 0, hasAccessory ? 1 : 2),
                _ => (2, hasLayer ? 1 : 0, hasLayer ? 1 : 2)
            };
            Grid.SetColumn(button, column); Grid.SetRow(button, row); Grid.SetRowSpan(button, height);
            string title = p.Role.Label() + " · " + p.Name;
            ToolTip.SetTip(button, title);
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => open(p);
            Composition.Children.Add(button);
        }
    }
}
