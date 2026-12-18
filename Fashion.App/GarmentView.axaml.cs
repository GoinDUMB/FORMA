using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Fashion.Core;

namespace Fashion.App;

public partial class GarmentView : UserControl
{
    private static readonly Dictionary<string, Bitmap> Cache = new();
    public bool HasPhoto { get; private set; }

    public GarmentView() => InitializeComponent();

    public void Show(Product product, bool label = true)
    {
        var bitmap = Load(product.ImagePath);
        HasPhoto = bitmap != null;
        bitmap ??= Load(product.SketchPath);
        Picture.Source = bitmap;
        CaptionBox.IsVisible = label && !HasPhoto && bitmap != null;
        Caption.Text = "Эскиз";
        Missing.IsVisible = bitmap == null;
        Missing.Text = product.Role.Label() + "\nИзображение пока недоступно";
    }

    private static Bitmap? Load(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return null;
        try
        {
            string data = Path.Combine(AppContext.BaseDirectory, "Data");
            string path = Path.GetFullPath(relativePath, data);
            string relative = Path.GetRelativePath(Path.Combine(data, "Images"), path);
            if (relative.StartsWith(".." + Path.DirectorySeparatorChar) || Path.IsPathRooted(relative)) return null;
            if (Cache.TryGetValue(path, out var saved)) return saved;
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            try { return Cache[path] = Bitmap.DecodeToWidth(stream, 720); }
            catch (NullReferenceException) { return null; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                                     or NotSupportedException or InvalidOperationException)
        { return null; }
    }
}
