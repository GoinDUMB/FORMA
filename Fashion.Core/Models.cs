using System.Text.Json.Serialization;

namespace Fashion.Core;

public enum Category { Top, Knitwear, Bottom, Outerwear, Footwear, Accessory }
public enum Role { Top, Bottom, Shoes, Layer, Accessory }
public enum Gender { Unspecified, Unisex, Women, Men }

public sealed class Product
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Brand { get; init; }
    public required Category Category { get; init; }
    public decimal? Price { get; init; }
    public Gender Gender { get; init; }
    public required string Color { get; init; }
    public required string Silhouette { get; init; }
    public required string[] Tags { get; init; }
    public required string[] Seasons { get; init; }
    public required int Expression { get; init; }
    public string? ImagePath { get; init; }
    public string? SketchPath { get; init; }
    public string? SourceUrl { get; init; }
    public bool Demo { get; init; }

    [JsonIgnore]
    public Role Role => Category switch
    {
        Category.Top => Role.Top, Category.Bottom => Role.Bottom,
        Category.Footwear => Role.Shoes, Category.Accessory => Role.Accessory,
        _ => Role.Layer
    };
}

public sealed class FeatureVotes
{
    public int Positive { get; set; }
    public int Negative { get; set; }
}

public sealed class UserState
{
    [JsonRequired] public int Version { get; init; } = 1;
    public bool TestCompleted { get; set; }
    public int NextTest { get; set; } = 1;
    public Dictionary<string, FeatureVotes> Preferences { get; set; } = new();
    public HashSet<string> DislikedIds { get; set; } = new();
    [JsonRequired] public Dictionary<string, int> Weights { get; set; } = new();
    [JsonRequired] public HashSet<string> Favorites { get; init; } = new();
    [JsonRequired] public List<SavedLook> Looks { get; init; } = new();
}

public sealed record LocalProfile(string Id, string Name);
public sealed class ProfileIndex
{
    public string? ActiveId { get; set; }
    public List<LocalProfile> Profiles { get; set; } = [];
}

public sealed record SavedLook(string Name, string[] ProductIds, string Description, string? Season);
public sealed record CatalogFilter(string? Brand = null, Category? Category = null,
    Gender? Gender = null, decimal? MaxPrice = null, string? Query = null);
public sealed record LookOptions(string? Mood = null, string? Season = null, string? Occasion = null);

public sealed record Outfit(string Name, IReadOnlyList<Product> Items, string Description, string? Season)
{
    public string CompositionKey => string.Join("\n", Items.Select(p => p.Id).Order(StringComparer.Ordinal));

    public decimal KnownTotal => Items.Sum(p => p.Price ?? 0);
    public int UnknownPriceCount => Items.Count(p => !p.Price.HasValue);

    public decimal? Total => Items.Count > 0 && Items.All(p => p.Price.HasValue)
        ? Items.Sum(p => p.Price!.Value) : null;

    public Role[] Missing => new[] { Role.Top, Role.Bottom, Role.Shoes, Role.Layer }
        .Where(r => r == Role.Layer ? Season == "зима" && Items.All(p => p.Category != Category.Outerwear)
            : Items.All(p => p.Role != r)).ToArray();

    public SavedLook Snapshot() => new(Name, Items.Select(p => p.Id).ToArray(), Description, Season);
}
