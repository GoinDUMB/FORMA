namespace Fashion.Core;

public static class OutfitService
{
    private sealed record Template(string Name, string[] Tops, string[] Bottoms, int TopAccent, int BottomAccent);
    private static readonly Template[] Templates =
    [
        new("Контраст объёмов", ["прилегающий", "укороченный"], ["широкий", "клёш"], 1, 3),
        new("Свободная форма", ["свободный", "прямой"], ["широкий", "прямой"], 2, 1),
        new("Акцент на верх", ["объёмный", "свободный", "структурный"], ["прямой", "прилегающий"], 3, 1)
    ];
    private static readonly string[] Neutrals = ["чёрный", "серый", "белый", "бежевый", "серебристый"];
    private const double MainReusePenalty = 2.5, OptionalReusePenalty = 1.0, AccessoryMinimum = 1.2;

    private static UserState Legacy(IReadOnlyDictionary<string, int> weights) =>
        new() { Weights = weights.ToDictionary(pair => pair.Key, pair => pair.Value) };

    public static List<Outfit> Build(IReadOnlyList<Product> catalog, IReadOnlyDictionary<string, int> weights,
        LookOptions? options = null, Product? anchor = null) => Build(catalog, Legacy(weights), options, anchor);
    public static Outfit? Replace(IReadOnlyList<Product> catalog, IReadOnlyDictionary<string, int> weights,
        LookOptions options, Outfit look, Product item, Product? anchor, IReadOnlySet<string> otherCompositions) =>
        Replace(catalog, Legacy(weights), options, look, item, anchor, otherCompositions);
    public static List<Outfit> More(IReadOnlyList<Product> catalog, IReadOnlyDictionary<string, int> weights,
        LookOptions options, IReadOnlyList<Outfit> previous, Product? anchor, IReadOnlySet<string> seen) =>
        More(catalog, Legacy(weights), options, previous, anchor, seen);

    public static string NumberedName(int number) => $"Образ {number:00}";

    public static List<Outfit> Build(IReadOnlyList<Product> catalog, UserState state,
        LookOptions? options = null, Product? anchor = null)
    {
        options ??= new();
        if (anchor != null && options.Season != null && !anchor.Seasons.Contains(options.Season))
            return [new(NumberedName(1), [anchor], "Для основы выберите один из её сезонов.", options.Season)];

        var pool = CandidatePool(catalog, state, options).ToList();
        var results = new List<Outfit>();
        foreach (var template in Templates)
        {
            var items = new List<Product>();
            if (anchor != null) items.Add(anchor);
            foreach (var role in Enum.GetValues<Role>())
            {
                if (items.Any(p => p.Role == role)) continue;
                if (role == Role.Layer && options.Season == "лето") continue;
                var best = pool.Where(p => p.Role == role && CanJoin(p, items))
                    .Where(p => role != Role.Layer || options.Season != "зима" || p.Category == Category.Outerwear)
                    .OrderByDescending(p => CandidateScore(p, items, state, options, template)
                        - (role == Role.Accessory ? OptionalReusePenalty : MainReusePenalty)
                            * results.Count(look => look.Items.Contains(p))).FirstOrDefault();
                if (best != null && (role != Role.Accessory ||
                    CandidateScore(best, items, state, options, template) >= AccessoryMinimum)) items.Add(best);
            }
            if (items.Count == 0 || results.Any(look => look.Items.ToHashSet().SetEquals(items))) continue;
            results.Add(new(NumberedName(results.Count + 1), items.OrderBy(p => p.Role).ToList(),
                Describe(items), options.Season));
        }
        return results;
    }

    public static Outfit? Replace(IReadOnlyList<Product> catalog, UserState state,
        LookOptions options, Outfit look, Product item, Product? anchor, IReadOnlySet<string> otherCompositions) =>
        Alternatives(catalog, state, options, look, item, anchor, sameCategory: true)
            .Select(candidate => candidate.Look)
            .FirstOrDefault(candidate => !otherCompositions.Contains(candidate.CompositionKey));

    public static Outfit? RemoveOptional(Outfit look, Product item, Product? anchor, LookOptions options)
    {
        if (!look.Items.Contains(item) || item.Id == anchor?.Id ||
            item.Role is not (Role.Accessory or Role.Layer) ||
            item.Role == Role.Layer && (options.Season ?? look.Season) == "зима") return null;
        var items = look.Items.Where(p => p != item).ToList();
        return look with { Items = items, Description = Describe(items) };
    }

    public static List<Outfit> More(IReadOnlyList<Product> catalog, UserState state,
        LookOptions options, IReadOnlyList<Outfit> previous, Product? anchor, IReadOnlySet<string> seen)
    {
        var candidates = previous.SelectMany(look => look.Items.SelectMany(item =>
                Alternatives(catalog, state, options, look, item, anchor, sameCategory: false)))
            .Where(candidate => !seen.Contains(candidate.Look.CompositionKey))
            .OrderByDescending(candidate => candidate.Score)
            .DistinctBy(candidate => candidate.Look.CompositionKey).ToList();
        var result = new List<Outfit>();
        while (result.Count < Templates.Length && candidates.Count > 0)
        {
            var best = candidates.OrderByDescending(candidate => candidate.Score -
                result.Sum(look => look.Items.Intersect(candidate.Look.Items)
                    .Sum(p => p.Role == Role.Accessory ? OptionalReusePenalty : MainReusePenalty))).First();
            result.Add(best.Look with { Name = NumberedName(result.Count + 1) });
            candidates.Remove(best);
        }
        return result;
    }

    private static IEnumerable<(Outfit Look, double Score)> Alternatives(IReadOnlyList<Product> catalog,
        UserState state, LookOptions options, Outfit look, Product item,
        Product? anchor, bool sameCategory)
    {
        if (item.Id == anchor?.Id || !look.Items.Contains(item)) yield break;
        var otherItems = look.Items.Where(p => p != item).ToList();
        if (options.Season != null && otherItems.Any(p => !p.Seasons.Contains(options.Season))) yield break;

        var template = Templates.MaxBy(t => otherItems.Sum(p => TemplateFit(p, t)))!;
        var otherIds = otherItems.Select(p => p.Id).ToHashSet();
        var candidates = CandidatePool(catalog, state, options)
            .Where(p => p.Role == item.Role && (!sameCategory || p.Category == item.Category)
                && p.Id != item.Id && !otherIds.Contains(p.Id) && CanJoin(p, otherItems)
                && (options.Season != "зима" || p.Role != Role.Layer || p.Category == Category.Outerwear))
            .Select(p => (Item: p, Score: CandidateScore(p, otherItems, state, options, template)))
            .Where(candidate => candidate.Item.Role != Role.Accessory || candidate.Score >= AccessoryMinimum)
            .OrderByDescending(candidate => candidate.Score);
        foreach (var candidate in candidates)
        {
            var items = look.Items.Select(p => p == item ? candidate.Item : p).ToList();
            yield return (look with { Items = items, Description = Describe(items) }, candidate.Score);
        }
    }

    private static IEnumerable<Product> CandidatePool(IReadOnlyList<Product> catalog,
        UserState state, LookOptions options) =>
        catalog.Where(p => (options.Season == null || p.Seasons.Contains(options.Season))
            && !state.DislikedIds.Contains(p.Id)
            && RecommendationService.Score(p, state) > -2);

    private static double CandidateScore(Product item, List<Product> others, UserState state,
        LookOptions options, Template template) => RecommendationService.Score(item, state) + ContextFit(item, options)
            + TemplateFit(item, template) + Compatibility(item, others) + AccessoryFit(item, options);

    private static double AccessoryFit(Product item, LookOptions options)
    {
        if (item.Role != Role.Accessory) return 0;
        if (item.Name.Contains("wallet", StringComparison.OrdinalIgnoreCase)) return -2.5;
        if (item.Name.Contains("gloves", StringComparison.OrdinalIgnoreCase) && options.Season == "зима") return 0.8;
        return 0;
    }

    private static bool CanJoin(Product item, List<Product> items) =>
        item.Seasons.Any(s => items.All(p => p.Seasons.Contains(s))) &&
        !items.Any(p => (p.Gender == Gender.Men && item.Gender == Gender.Women) ||
                        (p.Gender == Gender.Women && item.Gender == Gender.Men));

    private static double TemplateFit(Product p, Template pattern)
    {
        bool upper = p.Role is Role.Top or Role.Layer;
        if (!upper && p.Role != Role.Bottom) return 0;
        var shapes = upper ? pattern.Tops : pattern.Bottoms;
        var accent = upper ? pattern.TopAccent : pattern.BottomAccent;
        return (shapes.Contains(p.Silhouette) ? 1.5 : 0) + 0.6 * (2 - Math.Abs(p.Expression - accent));
    }

    private static double Compatibility(Product p, List<Product> items)
    {
        if (items.Count == 0) return 0;
        double palette = items.Average(other => ColorFit(p.Color, other.Color));
        double style = items.Average(other => Math.Min(2, p.Tags.Intersect(other.Tags).Count()) * 0.6);
        double accent = items.Any(other => other.Expression == 3) ? (2 - p.Expression) * 0.6 : 0;
        if (p.Expression == 3) accent -= 0.7 * items.Count(other => other.Expression == 3);
        return palette + style + accent;
    }

    private static double ColorFit(string a, string b)
    {
        if (a == "не указан" || b == "не указан") return 0;
        bool earthTones = (a is "оливковый" or "коричневый") && (b is "оливковый" or "коричневый");
        return a == b || Neutrals.Contains(a) || Neutrals.Contains(b) || earthTones ? 1 : -0.5;
    }

    private static double ContextFit(Product p, LookOptions options)
    {
        bool Has(params string[] tags) => p.Tags.Intersect(tags).Any();
        double mood = options.Mood switch
        {
            "сдержанный" => (3 - p.Expression) + (Has("minimal", "muted") ? 1 : 0),
            "расслабленный" => Has("oversized", "baggy", "vintage") ? 2.5 : 0,
            "выразительный" => p.Expression - 1 + (Has("graphic", "colorful") ? 1 : 0),
            "экспериментальный" => (Has("deconstructed", "avant-garde", "flared") ? 3 : 0)
                + (p.Expression - 1) * 0.6,
            _ => 0
        };
        double occasion = options.Occasion switch
        {
            "на каждый день" => p.Expression <= 2 ? 1 : 0,
            "прогулка" => Has("military", "oversized", "baggy") ? 1.8 : 0,
            "учёба или работа" => (3 - p.Expression) * 0.8 + (Has("minimal") ? 1 : 0),
            "вечернее мероприятие" => Has("graphic", "avant-garde", "fitted") ? 2 : 0,
            _ => 0
        };
        return mood + occasion;
    }

    public static string Describe(IReadOnlyList<Product> items)
    {
        var top = items.FirstOrDefault(p => p.Role == Role.Top);
        var bottom = items.FirstOrDefault(p => p.Role == Role.Bottom);
        if (top != null && bottom != null)
        {
            string? shape = (top.Silhouette, bottom.Silhouette) switch
            {
                ("прилегающий" or "укороченный", "широкий" or "клёш") => "Компактный верх подчёркивает ширину брюк.",
                ("свободный" or "объёмный", "широкий") => "Свободный верх поддерживает объём широких брюк.",
                (_, "клёш") => "Расклешённые брюки задают силуэт образа.",
                _ => null
            };
            if (shape != null) return shape;
        }
        var repeated = items.SelectMany(p => p.Tags).GroupBy(t => t)
            .Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (repeated != null) return $"Общий мотив — {Vocabulary.Tags[repeated.Key]}.";
        if (items.Count > 1 && items.Any(p => Neutrals.Contains(p.Color)))
            return "Нейтральные оттенки связывают палитру.";
        if (items.Count > 1) return "Вещи подходят для одного сезона.";
        return items.Count == 1 ? "Основа для будущего комплекта." : "";
    }
}
