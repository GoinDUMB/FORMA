using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Fashion.Core;

public static class StorageService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static string StatePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "FormaStudy", "state.json");

    public static string ProfilePath(string legacyPath, string id) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(legacyPath))!, "profiles", id + ".json");

    private static string IndexPath(string legacyPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(legacyPath))!, "profiles.json");

    public static ProfileIndex OpenProfiles(string legacyPath)
    {
        var path = IndexPath(legacyPath);
        if (File.Exists(path))
        {
            var index = JsonSerializer.Deserialize<ProfileIndex>(File.ReadAllText(path), Json)
                ?? throw new InvalidDataException("Список профилей повреждён.");
            if (index.Profiles == null || index.Profiles.Any(p => p == null ||
                !Guid.TryParseExact(p.Id, "N", out _) || string.IsNullOrWhiteSpace(p.Name)) ||
                index.Profiles.Select(p => p.Id).Distinct().Count() != index.Profiles.Count ||
                (index.Profiles.Count > 0 && index.ActiveId == null) ||
                (index.ActiveId != null && index.Profiles.All(p => p.Id != index.ActiveId)))
                throw new InvalidDataException("Список профилей повреждён.");
            return index;
        }
        var first = new LocalProfile(Guid.NewGuid().ToString("N"), "Основной");
        var state = Load(legacyPath);
        Save(state, ProfilePath(legacyPath, first.Id));
        var created = new ProfileIndex { ActiveId = first.Id, Profiles = [first] };
        SaveProfiles(created, legacyPath);
        return created;
    }

    public static void SaveProfiles(ProfileIndex index, string legacyPath)
    {
        var path = IndexPath(legacyPath);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            using (var stream = File.Create(temp)) JsonSerializer.Serialize(stream, index, Json);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static List<Product> ReadCatalog(string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<List<Product>>(stream, Json)
            ?? throw new InvalidDataException("Ожидается массив вещей.");
        var ids = new HashSet<string>();
        foreach (var p in catalog)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Id) || !ids.Add(p.Id) ||
                string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Brand) ||
                string.IsNullOrWhiteSpace(p.Color) || string.IsNullOrWhiteSpace(p.Silhouette) ||
                p.Expression is < 1 or > 3 || p.Price < 0 || p.Tags == null ||
                p.Tags.Any(t => t == null || !Vocabulary.Tags.ContainsKey(t)) || p.Tags.Distinct().Count() != p.Tags.Length ||
                p.Seasons == null || p.Seasons.Length == 0 || p.Seasons.Except(Vocabulary.Seasons).Any() ||
                (p.SourceUrl != null && !IsWebLink(p.SourceUrl)))
                throw new InvalidDataException($"Проверьте поля и уникальность ID в записи «{p?.Id}».");
        }
        return catalog;
    }

    public static bool IsWebLink(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0;

    public static UserState ReadState(Stream stream)
    {
        var state = JsonSerializer.Deserialize<UserState>(stream, Json);
        if (state == null || state.Version != 1 || state.Weights == null || state.Favorites == null || state.Looks == null ||
            state.NextTest is < 1 or > 3 || state.Preferences == null || state.DislikedIds == null ||
            state.Preferences.Any(pair => pair.Value == null || pair.Value.Positive < 0 || pair.Value.Negative < 0 ||
                pair.Value.Positive + pair.Value.Negative > RecommendationService.TestLength ||
                !(pair.Key.StartsWith("tag:") && Vocabulary.Tags.ContainsKey(pair.Key[4..]) ||
                  pair.Key.StartsWith("color:") || pair.Key.StartsWith("shape:") ||
                  pair.Key is "expression:1" or "expression:2" or "expression:3")) ||
            state.DislikedIds.Any(string.IsNullOrWhiteSpace) ||
            state.Weights.Any(pair => !Vocabulary.Tags.ContainsKey(pair.Key) || Math.Abs((long)pair.Value) > RecommendationService.TestLength) ||
            state.Favorites.Any(string.IsNullOrWhiteSpace) ||
            state.Looks.Any(l => l == null || string.IsNullOrWhiteSpace(l.Name) || l.Description == null ||
                l.ProductIds == null || l.ProductIds.Length is 0 or > 5 || l.ProductIds.Any(string.IsNullOrWhiteSpace) ||
                l.ProductIds.Distinct().Count() != l.ProductIds.Length || (l.Season != null && !Vocabulary.Seasons.Contains(l.Season))))
            throw new InvalidDataException("Формат или версия профиля не поддерживается.");
        if (state.Favorites.Remove("fa-trophy")) state.Favorites.Add("fa-teeth");
        for (int i = 0; i < state.Looks.Count; i++)
        {
            var look = state.Looks[i];
            if (!look.ProductIds.Contains("fa-trophy")) continue;
            state.Looks[i] = look with
            {
                ProductIds = look.ProductIds.Select(id => id == "fa-trophy" ? "fa-teeth" : id)
                    .Distinct().ToArray()
            };
        }
        return state;
    }

    public static UserState Load(string path)
    {
        if (!File.Exists(path)) return new();
        using var stream = File.OpenRead(path);
        return ReadState(stream);
    }

    public static void Save(UserState state, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            using (var stream = File.Create(temp)) WriteState(state, stream);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void WriteState(UserState state, Stream stream) => JsonSerializer.Serialize(stream, state, Json);
}
