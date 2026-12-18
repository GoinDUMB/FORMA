using Avalonia;
using Avalonia.Controls;
using Fashion.Core;

namespace Fashion.App;

public partial class LookCard : UserControl
{
    public LookCard() => InitializeComponent();

    public LookCard(Outfit look, Product? anchor, bool saved, Action<Product> open, Action<LookCard> toggle,
        Action<LookCard, Product>? replace, Action<LookCard, Product>? remove, int absent = 0) : this()
    {
        Board.Content = new LookBoard(look, open);
        BoardFrame.IsVisible = look.Items.Count > 0;
        LookName.Text = look.Name;
        Description.Text = look.Description;
        Description.IsVisible = !string.IsNullOrEmpty(look.Description);
        foreach (var p in look.Items)
        {
            var link = new Button { Content = new TextBlock { Text = p.Role.Label() + " · " + p.Name, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, Margin = new Thickness(0, 0, 8, 0) };
            link.Classes.Add("plain");
            link.Click += (_, _) => open(p);
            Pieces.Children.Add(link);
        }
        var gaps = new List<string>();
        if (look.Missing.Length > 0) gaps.Add("Не удалось подобрать: " + string.Join(", ", look.Missing.Select(r =>
            r == Role.Layer && look.Season == "зима" ? "зимнюю верхнюю одежду" : r.Label().ToLowerInvariant())) + ".");
        if (absent > 0) gaps.Add(absent == 1 ? "Одна вещь этого образа больше недоступна в каталоге."
            : $"В этом образе есть вещи, которые больше недоступны в каталоге ({absent}).");
        Gaps.Text = string.Join(" ", gaps);
        Gaps.IsVisible = gaps.Count > 0;
        Amount.Text = PriceText(look, absent);
        ShowSaved(saved);
        SaveButton.Click += (_, _) => toggle(this);

        var editable = look.Items.Where(p => p.Id != anchor?.Id).ToArray();
        ReplaceButton.IsVisible = replace != null && editable.Length > 0;
        ReplacementItems.ItemsSource = editable.Select(p => $"{p.Role.Label()} · {p.Name}").ToList();
        ReplaceButton.Click += (_, _) =>
        {
            ReplacementPanel.IsVisible = !ReplacementPanel.IsVisible;
            ReplaceButton.Content = ReplacementPanel.IsVisible ? "Отмена" : "Заменить вещь";
            Feedback.IsVisible = false;
            if (ReplacementPanel.IsVisible) ReplacementItems.Focus();
        };
        ReplacementItems.SelectionChanged += (_, _) =>
        {
            int selected = ReplacementItems.SelectedIndex;
            ApplyReplacement.IsEnabled = selected >= 0;
            RemoveItem.IsEnabled = selected >= 0 && remove != null &&
                (editable[selected].Role == Role.Accessory ||
                 editable[selected].Role == Role.Layer && look.Season != "зима");
        };
        ApplyReplacement.Click += (_, _) =>
        {
            if (ReplacementItems.SelectedIndex >= 0) replace?.Invoke(this, editable[ReplacementItems.SelectedIndex]);
        };
        RemoveItem.Click += (_, _) =>
        {
            if (ReplacementItems.SelectedIndex >= 0) remove?.Invoke(this, editable[ReplacementItems.SelectedIndex]);
        };
        SizeChanged += (_, e) =>
        {
            if (BoardFrame.IsVisible) MainWindow.ArrangeSpread(Spread, Info, e.NewSize.Width < 680, "1.15*,1*");
            else Grid.SetColumnSpan(Info, 2);
        };
        if (!BoardFrame.IsVisible) Grid.SetColumn(Info, 0);
    }

    public void ShowSaved(bool saved) => SaveButton.Content = saved ? "Убрать из избранного" : "Сохранить образ";

    public void ShowFeedback(string message)
    {
        Feedback.Text = message;
        Feedback.IsVisible = true;
    }

    public void FocusReplacement() => ReplaceButton.Focus();

    private static string PriceText(Outfit look, int absent)
    {
        if (look.Items.Count == 0) return "Стоимость недоступна";
        if (look.UnknownPriceCount == look.Items.Count && absent == 0) return "Цены всех вещей неизвестны";
        var text = (look.UnknownPriceCount > 0 || absent > 0 ? "Известная сумма · " : "Сумма вещей · ")
            + ProductTile.Money(look.KnownTotal);
        if (look.UnknownPriceCount > 0)
            text += look.UnknownPriceCount == 1 ? " + 1 вещь без указанной цены"
                : $" + {look.UnknownPriceCount} {(look.UnknownPriceCount <= 4 ? "вещи" : "вещей")} без указанной цены";
        if (absent > 0)
            text += absent == 1 ? " + 1 недоступная вещь" : $" + {absent} недоступных вещей";
        return text;
    }
}
