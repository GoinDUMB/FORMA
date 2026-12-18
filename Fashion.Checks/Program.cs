using Fashion.Core;

var catalog = StorageService.ReadCatalog(Path.Combine(AppContext.BaseDirectory, "products.json"));
var state = new UserState();
var quiz = RecommendationService.TestSet(catalog);
Check(quiz.Count == Math.Min(25, catalog.Count) && quiz.Distinct().Count() == quiz.Count, "Разные вещи в тесте");
Check(quiz.Select(p => p.Category).Distinct().Count() == catalog.Select(p => p.Category).Distinct().Count(), "Разные категории");
var cold = RecommendationService.Recommend(catalog, state);
Check(cold.Take(6).Select(p => p.Brand).Distinct().Count() >= 3, "Разнообразие без профиля");
var item = catalog.First(p => p.Tags.Length >= 2);
var singleWeight = new Dictionary<string, int> { [item.Tags[0]] = 2 };
Check(RecommendationService.Score(item, singleWeight) == 2.0 / item.Tags.Length, "Среднее с нулём для неизвестного тега");
RecommendationService.Vote(state.Weights, item, 0);
Check(state.Weights.Count == 0, "Пропуск");
RecommendationService.Vote(state.Weights, item, 1);
Check(item.Tags.All(t => state.Weights[t] == 1), "Положительный ответ");
RecommendationService.Vote(state.Weights, item, -1);
Check(state.Weights.Count == 0, "Противоположные ответы взаимно погашаются");
foreach (var p in quiz) RecommendationService.Vote(state.Weights, p, p.Tags.Contains("graphic") ? 1 : -1);
state.TestCompleted = true;
Check(!cold.SequenceEqual(RecommendationService.Recommend(catalog, state)), "Ответы меняют выдачу");
var budget = RecommendationService.Rank(catalog, state.Weights, new(MaxPrice: 5000));
Check(budget.Count > 0 && budget.All(p => p.Price <= 5000), "Бюджет исключает неизвестную цену");
var filtered = RecommendationService.Rank(catalog, state.Weights, new(item.Brand, item.Category, item.Gender));
Check(filtered.Contains(item) && filtered.All(p => p.Brand == item.Brand && p.Category == item.Category), "Совместная фильтрация");
var search = RecommendationService.Rank(catalog, state.Weights, new(Category: Category.Outerwear, MaxPrice: 9000, Query: "  cOrE  "));
Check(search.Select(p => p.Id).SequenceEqual(["ap-core"]), "Поиск по названию вместе с категорией и бюджетом");
var brandSearch = RecommendationService.Rank(catalog, state.Weights, new(Query: "andrey pavlov"));
Check(brandSearch.Contains(item) && brandSearch.All(p => p.Brand == item.Brand), "Поиск по бренду");
Check(catalog.Count >= 41 && catalog.Select(p => p.Id).Distinct().Count() == catalog.Count &&
      catalog.All(p => p.Id != "ap-love") && catalog.All(p => StorageService.IsWebLink(p.SourceUrl)),
      "Каталог расширяем, ID и прямые ссылки корректны, LOVE Necklace исключена");

var looks = OutfitService.Build(catalog, state.Weights);
Check(looks.Count == 3 && looks.All(l => l.Missing.Length == 0), "Три комплекта из начального каталога");
string Signature(IEnumerable<Outfit> outfits) => string.Join("|", outfits.Select(l => string.Join(",", l.Items.Select(p => p.Id))));
Check(Signature(looks) == Signature(OutfitService.Build(catalog, state.Weights)), "Детерминированность");
foreach (var anchor in catalog)
foreach (var season in Vocabulary.Seasons.Append(null))
{
    var variants = OutfitService.Build(catalog, state.Weights, new(Season: season), anchor);
    Ensure(variants.Count is >= 1 and <= 3, "Число вариантов");
    foreach (var look in variants)
    {
        Ensure(look.Items.Contains(anchor), "Основа потеряна");
        Ensure(look.Items.Select(p => p.Role).Distinct().Count() == look.Items.Count, "Роль повторена");
        Ensure(look.Items.Count == 1 || season == null || look.Items.All(p => p.Seasons.Contains(season)), "Сезон");
        Ensure(Vocabulary.Seasons.Any(s => look.Items.All(p => p.Seasons.Contains(s))), "Общий сезон");
    }
    Ensure(variants.Select(l => string.Join(",", l.Items.Select(p => p.Id).Order())).Distinct().Count() == variants.Count, "Повтор комплекта");
}
Console.WriteLine($"OK  Основа, общая сезонность и уникальность ролей для всех вещей ({catalog.Count})");
Check(looks.Select(look => look.Name).SequenceEqual(["Образ 01", "Образ 02", "Образ 03"]), "Нейтральные названия образов");
var anchorOptions = new LookOptions(Mood: "сдержанный", Season: "осень", Occasion: "прогулка");
var anchored = OutfitService.Build(catalog, state.Weights, anchorOptions, item);
var composition = anchored[0];
var piece = composition.Items.First(p => p.Role == Role.Bottom);
var excluded = anchored.Skip(1).Select(look => look.CompositionKey).ToHashSet();
var updated = OutfitService.Replace(catalog, state.Weights, anchorOptions, composition, piece, item, excluded);
Check(updated != null && updated.Items.Count == composition.Items.Count && updated.Items.Contains(item) &&
      composition.Items.Where(p => p != piece).All(updated.Items.Contains) &&
      updated.Items.Single(p => p.Role == piece.Role).Category == piece.Category && !updated.Items.Contains(piece) &&
      updated.Items.All(p => p.Seasons.Contains("осень")) && !excluded.Contains(updated.CompositionKey),
      "Замена одной вещи с учётом категории, сезона и основы");
Check(OutfitService.Replace(catalog, state.Weights, anchorOptions, composition, item, item, excluded) == null &&
      OutfitService.Replace(composition.Items, state.Weights, anchorOptions, composition, piece, item, excluded) == null,
      "Фиксация основы и отсутствие альтернатив");
var seen = anchored.Select(look => look.CompositionKey).ToHashSet();
var more = OutfitService.More(catalog, state.Weights, anchorOptions, anchored, item, seen);
Check(more.Count == 3 && more.All(look => !seen.Contains(look.CompositionKey) && look.Items.Contains(item) &&
      look.Items.All(p => p.Seasons.Contains("осень"))) &&
      more.Select(look => look.CompositionKey).Distinct().Count() == more.Count, "Дополнительные варианты без повторов");
seen.UnionWith(more.Select(look => look.CompositionKey));
Check(OutfitService.More(catalog, state.Weights, anchorOptions, more, item, seen)
    .All(look => !seen.Contains(look.CompositionKey)), "Следующая выдача учитывает показанные составы");
Check(Vocabulary.Moods.Select(m => Signature(OutfitService.Build(catalog, state.Weights, new(Mood: m)))).Distinct().Count() > 1, "Характер меняет подбор");
Check(Vocabulary.Occasions.Select(o => Signature(OutfitService.Build(catalog, state.Weights, new(Occasion: o)))).Distinct().Count() > 1, "Назначение меняет подбор");
Check(Signature(OutfitService.Build(catalog, state.Weights, new(Season: "лето"))) !=
      Signature(OutfitService.Build(catalog, state.Weights, new(Season: "зима"))), "Смена сезона");
var unknown = catalog.First(p => p.Price == null);
var partial = OutfitService.Build([unknown], state.Weights).Single();
Check(partial.Missing.Length > 0 && partial.Total == null, "Неполный образ и неизвестная цена");
Check(OutfitService.Build([], state.Weights).Count == 0 && RecommendationService.TestSet([]).Count == 0, "Пустой каталог");

var temp = Path.Combine(Path.GetTempPath(), $"forma-check-{Guid.NewGuid():N}.json");
try
{
    state.Favorites.Add(item.Id);
    state.Favorites.Add(item.Id);
    state.Looks.Add(looks[0].Snapshot());
    StorageService.Save(state, temp);
    var restored = StorageService.Load(temp);
    Check(restored.TestCompleted && restored.Weights.OrderBy(p => p.Key).SequenceEqual(state.Weights.OrderBy(p => p.Key))
        && restored.Favorites.SetEquals([item.Id]) && restored.Looks[0].ProductIds.SequenceEqual(state.Looks[0].ProductIds),
        "Повторное чтение профиля, избранного и состава образа");
    using var export = new MemoryStream();
    StorageService.WriteState(restored, export);
    export.Position = 0;
    Check(StorageService.ReadState(export).Looks.Count == 1, "Экспорт и импорт JSON");
    var legacy = new UserState();
    legacy.Favorites.Add("fa-trophy");
    legacy.Looks.Add(new SavedLook("Старый образ", ["fa-trophy", "fa-teeth"], "", null));
    using var legacyExport = new MemoryStream();
    StorageService.WriteState(legacy, legacyExport);
    legacyExport.Position = 0;
    var migrated = StorageService.ReadState(legacyExport);
    Check(migrated.Favorites.SetEquals(["fa-teeth"]) &&
          migrated.Looks.Single().ProductIds.SequenceEqual(["fa-teeth"]),
          "Старые ссылки на дубль переходят к исходной вещи");
}
finally { if (File.Exists(temp)) File.Delete(temp); }
var sets = Enumerable.Range(1, 3).Select(n => RecommendationService.TestSet(catalog, n)).ToArray();
var quotas = new Dictionary<Category, int> { [Category.Top] = 6, [Category.Bottom] = 5,
    [Category.Knitwear] = 4, [Category.Outerwear] = 4, [Category.Footwear] = 3, [Category.Accessory] = 3 };
Check(sets.All(set => set.Count == 25 && quotas.All(q => set.Count(p => p.Category == q.Key) == q.Value))
    && sets.SelectMany(set => set).Select(p => p.Id).Distinct().Count() == 75,
    "Три сбалансированных теста по 25 без повторов");
Check(sets.All(set => set.Select(p => p.Brand).Distinct().Count() >= 4
    && set.Select(p => p.Color).Distinct().Count() >= 4
    && set.Select(p => p.Silhouette).Distinct().Count() >= 4
    && set.Select(p => p.Expression).Distinct().Count() >= 2), "Разнообразие каждого теста");
Check(RecommendationService.TestSet(catalog.Take(10).ToList(), 3).Count == 10,
    "Тест работает после сокращения каталога");
var cycle = new UserState();
for (int pass = 1; pass <= 3; pass++)
{
    Check(cycle.NextTest == pass, "Номер текущего теста");
    var votes = new Dictionary<string, FeatureVotes>();
    var disliked = new HashSet<string>();
    foreach (var p in RecommendationService.TestSet(catalog, cycle.NextTest))
    {
        int answer = p == sets[pass - 1][0] ? -1 : p == sets[pass - 1][1] ? 0 : 1;
        RecommendationService.Vote(votes, p, answer);
        if (answer < 0) disliked.Add(p.Id);
    }
    int previous = cycle.NextTest;
    var priorPreferences = cycle.Preferences;
    var priorDisliked = cycle.DislikedIds;
    var cancelled = new Dictionary<string, FeatureVotes>();
    RecommendationService.Vote(cancelled, sets[pass - 1][2], -1);
    Check(cycle.NextTest == previous && ReferenceEquals(cycle.Preferences, priorPreferences) && ReferenceEquals(cycle.DislikedIds, priorDisliked),
        "Отмена не меняет сохранённый профиль");
    RecommendationService.FinishTest(cycle, votes, disliked);
    Check(cycle.NextTest == pass % 3 + 1 && cycle.DislikedIds.SetEquals(disliked)
        && RecommendationService.Recommend(catalog, cycle).All(p => !disliked.Contains(p.Id)),
        "Завершение переключает тест и исключает отклонённые вещи");
}
var cyclePath = Path.Combine(Path.GetTempPath(), $"forma-cycle-{Guid.NewGuid():N}.json");
try
{
    cycle.Favorites.Add(item.Id);
    cycle.Looks.Add(looks[0].Snapshot());
    StorageService.Save(cycle, cyclePath);
    var reloaded = StorageService.Load(cyclePath);
    Check(reloaded.NextTest == 1 && reloaded.Preferences.Count > 0
        && reloaded.DislikedIds.SetEquals(cycle.DislikedIds)
        && reloaded.Favorites.SetEquals(cycle.Favorites) && reloaded.Looks.Count == 1,
        "Повторный запуск сохраняет тест, ответы, избранное и образы");
}
finally { if (File.Exists(cyclePath)) File.Delete(cyclePath); }
using var oldProfileJson = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
    $"{{\"version\":1,\"testCompleted\":true,\"weights\":{{}},\"favorites\":[\"{item.Id}\"],\"looks\":[]}}"));
var oldProfile = StorageService.ReadState(oldProfileJson);
Check(oldProfile.NextTest == 1 && oldProfile.Preferences.Count == 0
    && oldProfile.DislikedIds.Count == 0 && oldProfile.Favorites.Contains(item.Id),
    "Профиль прежней версии открывается без потери избранного");
var scoreProfile = new UserState();
scoreProfile.Preferences["color:" + item.Color] = new FeatureVotes { Positive = 2, Negative = 1 };
Check(Math.Abs(RecommendationService.Score(item, scoreProfile) - 0.3) < 0.000001,
    "Нормализация учитывает положительные и отрицательные ответы");
scoreProfile.Preferences["color:" + item.Color] = new FeatureVotes { Negative = 3 };
Check(RecommendationService.Score(item, scoreProfile) < 0
    && RecommendationService.Score(catalog.First(p => p.Color != item.Color), scoreProfile) == 0,
    "Отрицательный ответ снижает оценку, неизвестное нейтрально");
UserState MakeProfile(Func<Product, bool> likes)
{
    var profile = new UserState();
    var votes = new Dictionary<string, FeatureVotes>();
    foreach (var p in sets[0]) RecommendationService.Vote(votes, p, likes(p) ? 1 : -1);
    RecommendationService.FinishTest(profile, votes, []);
    return profile;
}
var minimalist = MakeProfile(p => p.Tags.Contains("minimal") || p.Tags.Contains("muted"));
var experimental = MakeProfile(p => p.Tags.Contains("avant-garde") || p.Tags.Contains("deconstructed") || p.Tags.Contains("graphic"));
var casual = MakeProfile(p => p.Tags.Contains("vintage") || p.Tags.Contains("oversized") || p.Tags.Contains("military"));
var selections = new[] { minimalist, experimental, casual }
    .Select(profile => RecommendationService.Recommend(catalog, profile).Select(p => p.Id).ToArray()).ToArray();
Check(selections.All(x => x.Length is > 0 and <= 12)
    && selections.Select(x => string.Join("|", x)).Distinct().Count() == 3
    && selections[0].Except(selections[1]).Any() && selections[1].Except(selections[2]).Any(),
    "Минималистичный, экспериментальный и повседневный профили получают разные рекомендации");
Check(new[] { minimalist, experimental, casual }.All(profile =>
    OutfitService.Build(catalog, profile).Count == 3), "Новая оценка совместима с подбором образов");
Check(new[] { minimalist, experimental, casual }
    .Select(profile => Signature(OutfitService.Build(catalog, profile)))
    .Distinct().Count() == 3, "Предпочтения влияют и на состав образов");
var winterLooks = OutfitService.Build(catalog, new UserState(), new(Season: "зима"));
Check(winterLooks.Count == 3 && winterLooks.All(look =>
    look.Items.Any(p => p.Category == Category.Outerwear) &&
    look.Items.Where(p => p.Role == Role.Shoes).All(p => p.Seasons.Contains("зима")) &&
    look.Missing.Length == 0), "Зимние образы содержат верхнюю одежду и сезонную обувь");
var winterMore = OutfitService.More(catalog, new UserState(), new(Season: "зима"), winterLooks,
    null, winterLooks.Select(look => look.CompositionKey).ToHashSet());
Check(winterMore.All(look => look.Items.Any(p => p.Category == Category.Outerwear)),
    "Другие зимние варианты не заменяют куртку худи");
var summerLooks = OutfitService.Build(catalog, new UserState(), new(Season: "лето"));
Check(summerLooks.Count == 3 && summerLooks.All(look =>
    look.Items.All(p => p.Role != Role.Layer && p.Id != "at-rudde")),
    "Летом не добавляются слой и тёплые перчатки");
Check(catalog.Single(p => p.Id == "at-rudde").Seasons.SequenceEqual(["весна", "осень", "зима"]),
    "Сезоны кожаных перчаток исправлены");
var dislikedForLooks = new UserState();
dislikedForLooks.DislikedIds.Add(winterLooks[0].Items[0].Id);
var withoutDisliked = OutfitService.Build(catalog, dislikedForLooks, new(Season: "зима"));
Check(withoutDisliked.All(look => look.Items.All(p => !dislikedForLooks.DislikedIds.Contains(p.Id))) &&
    OutfitService.Build(catalog, dislikedForLooks, new(Season: "зима"), winterLooks[0].Items[0])
        .All(look => look.Items.Contains(winterLooks[0].Items[0])),
    "Отрицательно оценённая вещь исключена, если пользователь не выбрал её основой");
var accessory = catalog.Single(p => p.Id == "fa-jig");
var removable = new Outfit("Пример", [item, accessory], "Исходное описание", "осень");
var removed = OutfitService.RemoveOptional(removable, accessory, item, new(Season: "осень"));
Check(removed != null && removed.Items.SequenceEqual([item]) &&
    removed.Description == OutfitService.Describe(removed.Items) &&
    OutfitService.RemoveOptional(removable, item, item, new(Season: "осень")) == null,
    "Аксессуар удаляется с пересчётом описания, основа сохраняется");
var autumnLayer = OutfitService.Build(catalog, new UserState(), new(Season: "осень"))[0];
var layerToRemove = autumnLayer.Items.First(p => p.Role == Role.Layer);
Check(OutfitService.RemoveOptional(autumnLayer, layerToRemove, null, new(Season: "осень")) is { } noLayer
    && noLayer.Items.All(p => p.Role != Role.Layer) &&
    OutfitService.RemoveOptional(winterLooks[0], winterLooks[0].Items.First(p => p.Role == Role.Layer),
        null, new(Season: "зима")) == null, "Слой можно убрать осенью, но нельзя убрать зимнюю куртку");
var unknownPrice = catalog.First(p => p.Price == null);
var knownPrice = catalog.First(p => p.Price > 0);
var partialPrice = new Outfit("Пример", [knownPrice, unknownPrice], "", null);
Check(partialPrice.KnownTotal == knownPrice.Price && partialPrice.UnknownPriceCount == 1 &&
    new Outfit("Пример", [unknownPrice], "", null).KnownTotal == 0,
    "Известные цены суммируются отдельно от неизвестных");
int CoreDifference(Outfit a, Outfit b) => a.Items.Where(p => p.Role != Role.Accessory)
    .Select(p => p.Id).Except(b.Items.Where(p => p.Role != Role.Accessory).Select(p => p.Id)).Count();
Check(Enumerable.Range(0, 3).All(i => Enumerable.Range(i + 1, 2 - i)
    .All(j => CoreDifference(looks[i], looks[j]) >= 2)),
    "Три основных образа отличаются хотя бы двумя основными вещами");
var profileFolder = Path.Combine(Path.GetTempPath(), "forma-users-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(profileFolder);
    var legacyPath = Path.Combine(profileFolder, "state.json");
    var original = new UserState { NextTest = 3, TestCompleted = true };
    original.Favorites.Add(item.Id);
    original.Looks.Add(looks[0].Snapshot());
    StorageService.Save(original, legacyPath);
    var index = StorageService.OpenProfiles(legacyPath);
    var mainId = index.ActiveId!;
    var mainPath = StorageService.ProfilePath(legacyPath, mainId);
    Check(index.Profiles.Single().Name == "Основной" && File.Exists(legacyPath) &&
        StorageService.Load(mainPath).Favorites.SetEquals(original.Favorites) &&
        StorageService.Load(mainPath).Looks.Count == 1 && StorageService.Load(mainPath).NextTest == 3,
        "Старый state.json перенесён в Основной без потери данных");
    var second = new LocalProfile(Guid.NewGuid().ToString("N"), "Анна");
    var third = new LocalProfile(Guid.NewGuid().ToString("N"), "Борис");
    index.Profiles.AddRange([second, third]);
    StorageService.Save(minimalist, StorageService.ProfilePath(legacyPath, second.Id));
    StorageService.Save(experimental, StorageService.ProfilePath(legacyPath, third.Id));
    index.ActiveId = third.Id;
    StorageService.SaveProfiles(index, legacyPath);
    var reopened = StorageService.OpenProfiles(legacyPath);
    Check(reopened.ActiveId == third.Id && reopened.Profiles.Count == 3 &&
        RecommendationService.Recommend(catalog, StorageService.Load(StorageService.ProfilePath(legacyPath, second.Id)))
            .Select(p => p.Id).SequenceEqual(RecommendationService.Recommend(catalog, minimalist).Select(p => p.Id)) &&
        !RecommendationService.Recommend(catalog, StorageService.Load(StorageService.ProfilePath(legacyPath, third.Id)))
            .Select(p => p.Id).SequenceEqual(RecommendationService.Recommend(catalog, minimalist).Select(p => p.Id)),
        "Три профиля сохраняют отдельные ответы и последний выбор");
    var secondState = StorageService.Load(StorageService.ProfilePath(legacyPath, second.Id));
    secondState.Favorites.Add(catalog[1].Id);
    secondState.Looks.Add(looks[1].Snapshot());
    StorageService.Save(secondState, StorageService.ProfilePath(legacyPath, second.Id));
    Check(!StorageService.Load(StorageService.ProfilePath(legacyPath, third.Id)).Favorites.Contains(catalog[1].Id)
        && StorageService.Load(mainPath).Looks.Count == 1,
        "Избранное и образы одного пользователя не попадают к другим");
    reopened.Profiles[1] = second with { Name = "Анна новая" };
    StorageService.SaveProfiles(reopened, legacyPath);
    Check(StorageService.OpenProfiles(legacyPath).Profiles[1].Name == "Анна новая" &&
        StorageService.Load(StorageService.ProfilePath(legacyPath, second.Id)).Looks.Count == 1,
        "Переименование сохраняет ID и данные");
    using var exportedUser = new MemoryStream();
    StorageService.WriteState(secondState, exportedUser);
    exportedUser.Position = 0;
    var importedUser = StorageService.ReadState(exportedUser);
    StorageService.Save(importedUser, StorageService.ProfilePath(legacyPath, second.Id));
    Check(StorageService.Load(StorageService.ProfilePath(legacyPath, second.Id)).Favorites.SetEquals(secondState.Favorites)
        && StorageService.Load(StorageService.ProfilePath(legacyPath, third.Id)).Favorites.Count == 0,
        "Импорт и экспорт затрагивают только выбранный профиль");
    reopened.Profiles.RemoveAt(1);
    reopened.ActiveId = mainId;
    StorageService.SaveProfiles(reopened, legacyPath);
    File.Delete(StorageService.ProfilePath(legacyPath, second.Id));
    Check(StorageService.OpenProfiles(legacyPath).Profiles.Count == 2 &&
        StorageService.OpenProfiles(legacyPath).ActiveId == mainId && File.Exists(mainPath),
        "Удаление профиля оставляет остальные данные");
}
finally { if (Directory.Exists(profileFolder)) Directory.Delete(profileFolder, recursive: true); }
Console.WriteLine("Все проверки пройдены.");

static void Ensure(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static void Check(bool condition, string message)
{
    Ensure(condition, message);
    Console.WriteLine("OK  " + message);
}
