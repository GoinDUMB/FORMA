using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Fashion.Core;

namespace Fashion.App;

public partial class MainWindow : Window
{
    private sealed record Location(string Page, Product? Item = null, Product? Anchor = null, LookSession? Session = null);
    private readonly Stack<(Location Place, double Offset)> history = new();
    private readonly List<Product> catalog = new();
    private readonly string legacyPath;
    private string statePath;
    private ProfileIndex profileIndex = new();
    private UserState state = new();
    private Location current = new("Home");
    private bool ready;
    private List<Product> questions = new();
    private Dictionary<string, FeatureVotes> answers = new();
    private HashSet<string> rejected = new();
    private int question;
    private readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private static readonly decimal?[] Budgets = [null, 3000, 5000, 8000, 12000, 20000];
    private static readonly Gender[] Directions = [Gender.Women, Gender.Men, Gender.Unisex, Gender.Unspecified];

    public MainWindow() : this(Path.Combine(AppContext.BaseDirectory, "Data", "products.json"), StorageService.StatePath) { }

    public MainWindow(string catalogPath, string profilePath)
    {
        InitializeComponent();
        noticeTimer.Tick += (_, _) => { noticeTimer.Stop(); Notice.IsVisible = false; };
        legacyPath = profilePath;
        statePath = profilePath;
        var problems = new List<string>();
        try { catalog = StorageService.ReadCatalog(catalogPath); }
        catch (Exception e) when (IsDataError(e)) { problems.Add("Каталог недоступен. " + e.Message); }
        try
        {
            profileIndex = StorageService.OpenProfiles(legacyPath);
            if (profileIndex.ActiveId is string id)
            {
                statePath = StorageService.ProfilePath(legacyPath, id);
                if (!File.Exists(statePath)) throw new InvalidDataException("Файл активного профиля не найден.");
                state = StorageService.Load(statePath);
            }
        }
        catch (Exception e) when (IsDataError(e))
        {
            needsRecoveryCopy = true;
            var indexPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(legacyPath))!, "profiles.json");
            if (File.Exists(indexPath))
                try { File.Copy(indexPath, indexPath + $".{Guid.NewGuid():N}.bak"); }
                catch (Exception) { }
            problems.Add("Не удалось прочитать профиль. Можно импортировать копию из PROFILE.");
        }
        Fill(BrandFilter, "Все бренды", catalog.Select(p => p.Brand).Distinct().Order());
        Fill(CategoryFilter, "Все категории", Enum.GetValues<Category>().Select(c => c.Label()));
        Fill(GenderFilter, "Все направления", Directions.Select(g => g.Label()));
        Fill(BudgetFilter, "Любая цена", Budgets.Skip(1).Select(p => "До " + ProductTile.Money(p)));
        Fill(Mood, "Любой характер", Vocabulary.Moods);
        Fill(Season, "Любой сезон", Vocabulary.Seasons);
        Fill(Occasion, "Любой повод", Vocabulary.Occasions);
        RefreshCurrentUser();
        ready = true;
        SizeChanged += (_, e) => ResizeLayout(e.NewSize.Width);
        ResizeLayout(Width);
        ShowPage(current);
        if (profileIndex.Profiles.Count == 0) Opened += async (_, _) => await CreateProfileCore();
        if (problems.Count > 0) Notify(string.Join(" ", problems), persistent: true);
    }

    private static void Fill(ComboBox box, string first, IEnumerable<string> options)
    {
        box.ItemsSource = new[] { first }.Concat(options).ToList();
        box.SelectedIndex = 0;
    }
    private static string? Choice(ComboBox box) => box.SelectedIndex > 0 ? box.SelectedItem as string : null;
    private static bool IsDataError(Exception e) => e is IOException or UnauthorizedAccessException
        or System.Text.Json.JsonException or ArgumentException or NotSupportedException or InvalidDataException;

    private void ResizeLayout(double width)
    {
        bool narrow = width < 710;
        double margin = width < 540 ? 14 : width < 850 ? 23 : 36;
        SearchBox.Width = Math.Clamp(width - 2 * margin - 6, 0, 340);
        Pages.Margin = new Thickness(margin, narrow ? 16 : 28, margin, 36);
        Header.Margin = new Thickness(margin, narrow ? 3 : 8);
        bool wrapNav = width < 600;
        Grid.SetColumn(Navigation, wrapNav ? 0 : 1);
        Grid.SetColumnSpan(Navigation, wrapNav ? 3 : 1);
        Grid.SetRow(Navigation, wrapNav ? 1 : 0);
        Navigation.HorizontalAlignment = wrapNav ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Navigation.Spacing = wrapNav ? 0 : 5;
        foreach (var b in Navigation.Children.OfType<Button>())
            b.Padding = new Thickness(wrapNav ? 7 : 12, wrapNav ? 6 : 10);
        Masthead.FontSize = wrapNav ? 24 : 32;
        HeroTitle.FontSize = narrow ? 39 : width < 1000 ? 50 : 66;
        HeroTitle.Text = narrow ? "Ваша подборка" : "Ваша\nподборка";
        ArrangeSpread(HomeSpread, HomeFeature, narrow, "0.85*,1.15*");
        ArrangeSpread(DetailSpread, DetailInfo, narrow, "1.15*,1*");
        ArrangeSpread(QuizSpread, QuizInfo, narrow, "1.1*,1*");
        QuizFrame.MaxHeight = narrow ? 310 : 520;
        int columns = width < 640 ? 2 : width < 960 ? 3 : 4;
        HomeShelf.Columns = CatalogShelf.Columns = SavedShelf.Columns = columns;
    }

    internal static void ArrangeSpread(Grid grid, Control second, bool stack, string wide)
    {
        grid.ColumnDefinitions = new ColumnDefinitions(stack ? "*" : wide);
        Grid.SetColumn(second, stack ? 0 : 1);
        Grid.SetRow(second, stack ? 1 : 0);
        grid.RowSpacing = stack ? 12 : 0;
    }

    private void Notify(string message, bool persistent = false)
    {
        noticeTimer.Stop();
        NoticeText.Text = message;
        Notice.IsVisible = true;
        if (!persistent) noticeTimer.Start();
    }
    private void DismissNotice(object? sender, RoutedEventArgs e)
    { noticeTimer.Stop(); Notice.IsVisible = false; }

    private void Navigate(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string page }) return;
        history.Clear();
        ShowPage(new(page));
    }
    private void Push(Location next)
    {
        history.Push((current, PageScroll.Offset.Y));
        ShowPage(next);
    }
    private void GoBack(object? sender, RoutedEventArgs e)
    {
        if (history.TryPop(out var previous)) ShowPage(previous.Place, previous.Offset);
        else ShowPage(new("Home"));
    }

    private void ShowPage(Location next, double offset = 0)
    {
        current = next;
        foreach (var panel in Pages.Children.OfType<Control>()) panel.IsVisible = panel.Name == next.Page;
        string tab = next.Page is "Detail" or "Quiz"
            ? history.Select(h => h.Place.Page).FirstOrDefault(p => p is not ("Detail" or "Quiz")) ?? "Home" : next.Page;
        foreach (var b in Navigation.Children.OfType<Button>()) b.Classes.Set("active", Equals(b.Tag, tab));
        ResetPrompt.IsVisible = false;
        switch (next.Page)
        {
            case "Home": RenderHome(); break;
            case "Explore": RenderCatalog(); break;
            case "Looks": RenderLooks(); break;
            case "Saved": RenderSaved(); break;
            case "Profile": RenderProfile(); break;
            case "Detail" when next.Item != null: RenderDetail(next.Item); break;
            case "Quiz": RenderQuestion(); break;
        }
        Dispatcher.UIThread.Post(() => PageScroll.Offset = new Vector(0, offset), DispatcherPriority.Loaded);
    }

    private void Shelf(UniformGrid grid, IEnumerable<Product> products, bool reasons = false)
    {
        grid.Children.Clear();
        foreach (var p in products)
            grid.Children.Add(new ProductTile(p, OpenItem, reasons ? RecommendationService.Explain(p, state) : null,
                state.Favorites.Contains(p.Id), ToggleProductFavorite)
                { Margin = new Thickness(0, 0, 12, 21) });
    }
    private void OpenItem(Product product) => Push(new("Detail", product));

    private void RenderHome()
    {
        var look = OutfitService.Build(catalog, state).FirstOrDefault();
        HomeFeature.IsVisible = look != null;
        FeaturedBoard.Content = look == null ? null : new LookBoard(look, OpenItem);
        FeaturedName.Text = look?.Name;
        HomeIntro.Text = state.TestCompleted ? "Вещи и сочетания из каталога, подобранные по вашим ответам."
            : "Оцените цвет, крой и детали в коротком тесте. По вашим ответам мы подберём вещи и образы.";
        HomeAction.Content = state.TestCompleted ? "Смотреть мои образы →" : "Пройти визуальный тест →";
        HomeAction.IsEnabled = catalog.Count > 0;
        UpdatePreferences.IsVisible = state.TestCompleted && catalog.Count > 0;
        HomeShelfTitle.Text = catalog.Count == 0 ? "Каталог пока пуст" : state.TestCompleted ? "Вещи для вас" : "Выбор редакции";
        if (catalog.Count == 0) HomeIntro.Text = "Добавьте вещи в Data/products.json и откройте приложение снова.";
        Shelf(HomeShelf, RecommendationService.Recommend(catalog, state), reasons: state.TestCompleted);
    }
    private void OnHomeAction(object? sender, RoutedEventArgs e)
    {
        if (state.TestCompleted) OpenFeatured(sender, e);
        else StartQuiz(sender, e);
    }
    private void OpenFeatured(object? sender, RoutedEventArgs e) { ClearOptions(); Push(new("Looks")); }

    private void FilterChanged(object? sender, SelectionChangedEventArgs e) { if (ready && current.Page == "Explore") RenderCatalog(); }
    private void SearchChanged(object? sender, TextChangedEventArgs e) { if (ready && current.Page == "Explore") RenderCatalog(); }
    private void ClearFilters(object? sender, RoutedEventArgs e)
    {
        ready = false;
        SearchBox.Text = "";
        BrandFilter.SelectedIndex = CategoryFilter.SelectedIndex = GenderFilter.SelectedIndex = BudgetFilter.SelectedIndex = 0;
        ready = true;
        RenderCatalog();
    }
    private void RenderCatalog()
    {
        var filter = new CatalogFilter(Choice(BrandFilter),
            CategoryFilter.SelectedIndex > 0 ? (Category)(CategoryFilter.SelectedIndex - 1) : null,
            GenderFilter.SelectedIndex > 0 ? Directions[GenderFilter.SelectedIndex - 1] : null,
            Budgets[Math.Max(0, BudgetFilter.SelectedIndex)], SearchBox.Text);
        var results = RecommendationService.Rank(catalog, state, filter);
        CatalogCount.Text = results.Count == 0 ? "Ничего не найдено. Измените запрос или сбросьте фильтры."
            : $"Найдено вещей: {results.Count} из {catalog.Count}";
        Shelf(CatalogShelf, results);
    }

    private void RenderDetail(Product p)
    {
        DetailArt.Show(p);
        DetailBrand.Text = p.Brand + (p.Demo ? " · ДЕМОНСТРАЦИОННАЯ ЗАПИСЬ" : "");
        DetailName.Text = p.Name; DetailPrice.Text = ProductTile.Money(p.Price);
        DetailReason.Text = RecommendationService.Explain(p, state);
        Favorite.Content = state.Favorites.Contains(p.Id) ? "Убрать из избранного" : "В избранное";
        DetailFacts.Text = $"{p.Category.Label()} · {p.Gender.Label()}\nЦвет — {p.Color}. Силуэт — {p.Silhouette}.\nСезоны — {string.Join(", ", p.Seasons)}. Выразительность — {p.Expression} из 3.";
        DetailTags.Text = string.Join("  /  ", p.Tags.Select(t => Vocabulary.Tags[t]));
        SourceLink.IsVisible = StorageService.IsWebLink(p.SourceUrl);
    }
    private async void OpenSource(object? sender, RoutedEventArgs e)
    {
        if (current.Item?.SourceUrl is not string address || !StorageService.IsWebLink(address)) return;
        try { if (!await Launcher.LaunchUriAsync(new Uri(address))) Notify("Система не смогла открыть браузер.", persistent: true); }
        catch (Exception e2) when (e2 is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { Notify("Не удалось открыть ссылку. " + e2.Message, persistent: true); }
    }

    private void ToggleFavorite(object? sender, RoutedEventArgs e)
    {
        if (current.Item is not Product p) return;
        ToggleProductFavorite(p);
        RenderDetail(p);
    }

    private bool ToggleProductFavorite(Product product)
    {
        bool saved = state.Favorites.Add(product.Id);
        if (!saved) state.Favorites.Remove(product.Id);
        Persist();
        if (current.Page == "Saved") RenderSaved();
        return saved;
    }

    private void RenderSaved()
    {
        var favorites = catalog.Where(p => state.Favorites.Contains(p.Id)).ToList();
        Shelf(SavedShelf, favorites);
        int absent = state.Favorites.Count - favorites.Count;
        EmptySavedItems.IsVisible = favorites.Count == 0 || absent > 0;
        EmptySavedItems.Text = absent > 0 ? $"Недоступно в текущем каталоге: {absent}." : "Нажмите на закладку в карточке вещи.";
        SavedLooks.Children.Clear();
        for (int i = 0; i < state.Looks.Count; i++)
        {
            var saved = state.Looks[i];
            var items = saved.ProductIds.Select(id => catalog.FirstOrDefault(p => p.Id == id)).OfType<Product>().DistinctBy(p => p.Role).ToList();
            var look = new Outfit(OutfitService.NumberedName(i + 1), items, OutfitService.Describe(items), saved.Season);
            SavedLooks.Children.Add(CreateLookCard(look, saved, saved.ProductIds.Length - items.Count));
        }
        if (state.Looks.Count == 0) SavedLooks.Children.Add(new TextBlock { Text = "Здесь появятся сохранённые образы из LOOKS." });
    }
}
