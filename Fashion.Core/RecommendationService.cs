namespace Fashion.Core;

public static class RecommendationService
{
    public const int TestLength = 25;
    public const double StyleWeight = 0.40, ColorWeight = 0.25, SilhouetteWeight = 0.25, ExpressionWeight = 0.10;
    public const double OutfitScoreScale = 6.0;
    private static readonly (Category Category, int Count)[] Quotas =
        [(Category.Top, 6), (Category.Bottom, 5), (Category.Knitwear, 4),
         (Category.Outerwear, 4), (Category.Footwear, 3), (Category.Accessory, 3)];
    private static readonly HashSet<string> StyleTags = Vocabulary.Tags.Keys.Except(
        ["dark", "colorful", "muted", "oversized", "fitted", "baggy", "flared"]).ToHashSet();

    public static List<Product> TestSet(IReadOnlyList<Product> catalog, int number = 1)
    {
        number = Math.Clamp(number, 1, 3);
        var used = new HashSet<string>();
        List<Product> chosen = [];
        for (int round = 1; round <= number; round++)
        {
            chosen = [];
            foreach (var (category, count) in Quotas)
                for (int i = 0; i < count; i++)
                {
                    var pool = catalog.Where(p => p.Category == category && !chosen.Contains(p)).ToList();
                    if (pool.Count == 0) break;
                    var next = pool.OrderBy(p => used.Contains(p.Id) ? 1 : 0)
                        .ThenByDescending(p => Diversity(p, chosen))
                        .ThenBy(p => p.Id, StringComparer.Ordinal).First();
                    chosen.Add(next);
                }
            while (chosen.Count < Math.Min(TestLength, catalog.Count))
            {
                var next = catalog.Where(p => !chosen.Contains(p))
                    .OrderBy(p => used.Contains(p.Id) ? 1 : 0)
                    .ThenByDescending(p => Diversity(p, chosen)).ThenBy(p => p.Id, StringComparer.Ordinal).First();
                chosen.Add(next);
            }
            used.UnionWith(chosen.Select(p => p.Id));
        }
        return chosen;
    }

    private static double Diversity(Product p, List<Product> chosen)
    {
        int Count<T>(Func<Product, T> key) => chosen.Count(x => EqualityComparer<T>.Default.Equals(key(x), key(p)));
        double contrast = chosen.Any(x => x.Color == p.Color && x.Silhouette != p.Silhouette) ? 1 : 0;
        contrast += chosen.Any(x => x.Silhouette == p.Silhouette && x.Color != p.Color) ? 1 : 0;
        return 3.0 / (1 + Count(x => x.Brand)) + 2.0 / (1 + Count(x => x.Color))
            + 2.0 / (1 + Count(x => x.Silhouette)) + 1.5 / (1 + Count(x => x.Expression))
            + p.Tags.Count(t => chosen.All(x => !x.Tags.Contains(t))) * 0.4 + contrast;
    }

    public static void FinishTest(UserState state, Dictionary<string, FeatureVotes> votes, HashSet<string> disliked)
    {
        state.Preferences = votes;
        state.DislikedIds = disliked;
        state.Weights = votes.Where(pair => pair.Key.StartsWith("tag:"))
            .ToDictionary(pair => pair.Key[4..], pair => pair.Value.Positive - pair.Value.Negative);
        state.TestCompleted = true;
        state.NextTest = state.NextTest % 3 + 1;
    }

    public static void Vote(Dictionary<string, FeatureVotes> votes, Product product, int direction)
    {
        if (direction == 0) return;
        var keys = product.Tags.Where(StyleTags.Contains).Select(t => "tag:" + t)
            .Concat(product.Color == "не указан" ? [] : ["color:" + product.Color])
            .Append("shape:" + product.Silhouette)
            .Append("expression:" + product.Expression).Distinct();
        foreach (var key in keys)
        {
            if (!votes.TryGetValue(key, out var value)) votes[key] = value = new();
            if (direction > 0) value.Positive++;
            else value.Negative++;
        }
    }

    public static double Score(Product product, IReadOnlyDictionary<string, int> weights) =>
        product.Tags.Length == 0 ? 0 : product.Tags.Average(tag => weights.GetValueOrDefault(tag));

    public static double PreferenceValue(FeatureVotes votes) =>
        (double)(votes.Positive - votes.Negative) / (votes.Positive + votes.Negative + 2);

    public static double Score(Product product, UserState state)
    {
        if (state.Preferences.Count == 0) return Score(product, state.Weights);
        double Feature(string key) => state.Preferences.TryGetValue(key, out var v)
            ? PreferenceValue(v) : 0;
        var style = product.Tags.Where(StyleTags.Contains).Distinct().ToArray();
        double styleScore = style.Length == 0 ? 0 : style.Average(t => Feature("tag:" + t));
        return OutfitScoreScale * (StyleWeight * styleScore + ColorWeight * (product.Color == "не указан" ? 0 : Feature("color:" + product.Color))
            + SilhouetteWeight * Feature("shape:" + product.Silhouette)
            + ExpressionWeight * Feature("expression:" + product.Expression));
    }

    public static List<Product> Rank(IEnumerable<Product> catalog, UserState state, CatalogFilter? filter = null)
    {
        filter ??= new();
        string query = filter.Query?.Trim() ?? "";
        return catalog.Where(p => (filter.Brand == null || p.Brand == filter.Brand) &&
            (filter.Category == null || p.Category == filter.Category) &&
            (filter.Gender == null || p.Gender == filter.Gender ||
             (p.Gender == Gender.Unisex && filter.Gender is Gender.Women or Gender.Men)) &&
            (filter.MaxPrice == null || p.Price <= filter.MaxPrice) &&
            (p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             p.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(p => Score(p, state)).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
    }

    public static List<Product> Recommend(IEnumerable<Product> catalog, UserState state, int limit = 12)
    {
        var pool = Rank(catalog, state).Where(p => !state.DislikedIds.Contains(p.Id)
            && (!state.TestCompleted || state.Preferences.Count == 0 || Score(p, state) >= -0.6)).ToList();
        var result = new List<Product>();
        while (result.Count < limit && pool.Count > 0)
        {
            var best = pool.OrderByDescending(p => Score(p, state)
                - 0.35 * result.Count(x => x.Category == p.Category)
                - 0.35 * result.Count(x => x.Brand == p.Brand)
                - 0.18 * p.Tags.Where(StyleTags.Contains).Sum(t => result.Count(x => x.Tags.Contains(t))))
                .First();
            result.Add(best);
            pool.Remove(best);
        }
        return result;
    }

    public static string Explain(Product product, UserState state)
    {
        if (state.Preferences.Count == 0)
        {
            var old = product.Tags.Where(t => state.Weights.GetValueOrDefault(t) > 0).Take(2)
                .Select(t => Vocabulary.Tags[t]).ToArray();
            return old.Length > 0 ? "Совпадение с вашим профилем — " + string.Join(" и ", old) + "."
                : "Из кураторской подборки независимых марок.";
        }
        double Value(string key) => state.Preferences.TryGetValue(key, out var v)
            ? PreferenceValue(v) : 0;
        var reasons = product.Tags.Where(StyleTags.Contains)
            .Select(t => (Label: Vocabulary.Tags[t], Value: Value("tag:" + t) * StyleWeight))
            .Append((Label: "цвет: " + product.Color, Value: product.Color == "не указан" ? 0 : Value("color:" + product.Color) * ColorWeight))
            .Append((Label: "силуэт: " + product.Silhouette, Value: Value("shape:" + product.Silhouette) * SilhouetteWeight))
            .Append((Label: "выразительность: " + product.Expression + "/3", Value: Value("expression:" + product.Expression) * ExpressionWeight))
            .Where(x => x.Value > 0.02).OrderByDescending(x => x.Value).Take(2).Select(x => x.Label).ToArray();
        return reasons.Length > 0 ? "Подходит вам: " + string.Join(", ", reasons) + "."
            : "Вариант для знакомства с каталогом.";
    }

    public static void Vote(Dictionary<string, int> weights, Product product, int direction)
    {
        if (direction == 0) return;
        foreach (var tag in product.Tags.Distinct())
        {
            int value = weights.GetValueOrDefault(tag) + Math.Sign(direction);
            if (value == 0) weights.Remove(tag); else weights[tag] = value;
        }
    }
    public static List<Product> Rank(IEnumerable<Product> catalog, IReadOnlyDictionary<string, int> weights,
        CatalogFilter? filter = null) => Rank(catalog,
            new UserState { Weights = weights.ToDictionary(pair => pair.Key, pair => pair.Value) }, filter);
}
