namespace Fashion.Core;

public static class Vocabulary
{
    public static readonly string[] Seasons = ["весна", "лето", "осень", "зима"];
    public static readonly string[] Moods = ["сдержанный", "расслабленный", "выразительный", "экспериментальный"];
    public static readonly string[] Occasions = ["на каждый день", "прогулка", "учёба или работа", "вечернее мероприятие"];
    public static readonly Dictionary<string, string> Tags = new()
    {
        ["dark"] = "тёмная палитра", ["minimal"] = "минимализм", ["grunge"] = "гранж",
        ["avant-garde"] = "авангард", ["graphic"] = "графика", ["distressed"] = "потёртости",
        ["deconstructed"] = "деконструкция", ["oversized"] = "объёмный крой",
        ["fitted"] = "прилегающий крой", ["baggy"] = "широкий крой", ["flared"] = "клёш",
        ["vintage"] = "винтажные детали", ["military"] = "милитари", ["muted"] = "приглушённые тона",
        ["colorful"] = "яркий цвет"
    };
    public static string Label(this Category value) => value switch
    {
        Category.Top => "Футболки, рубашки и лонгсливы", Category.Knitwear => "Худи и трикотаж",
        Category.Bottom => "Брюки и джинсы", Category.Outerwear => "Верхняя одежда",
        Category.Footwear => "Обувь", _ => "Головные уборы и аксессуары"
    };
    public static string Label(this Role value) => value switch
    {
        Role.Top => "Верх", Role.Bottom => "Низ", Role.Shoes => "Обувь",
        Role.Layer => "Слой", _ => "Аксессуар"
    };
    public static string Label(this Gender value) => value switch
    {
        Gender.Men => "Мужское", Gender.Women => "Женское",
        Gender.Unisex => "Унисекс", _ => "Не указано"
    };
}
