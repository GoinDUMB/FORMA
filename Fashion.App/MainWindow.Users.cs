using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Fashion.Core;

namespace Fashion.App;

public partial class MainWindow
{
    private void RefreshCurrentUser()
    {
        var active = profileIndex.Profiles.FirstOrDefault(p => p.Id == profileIndex.ActiveId);
        CurrentUser.Content = active == null ? "+ Профиль" : active.Name + " ▾";
        ProfilePath.Text = active == null ? "Профиль не выбран" : statePath;
    }

    private void OpenProfileMenu(object? sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var profile in profileIndex.Profiles)
        {
            var choice = new MenuItem { Header = (profile.Id == profileIndex.ActiveId ? "✓  " : "    ") + profile.Name };
            choice.Click += (_, _) => SwitchProfile(profile.Id);
            menu.Items.Add(choice);
        }
        var create = new MenuItem { Header = "+ Создать профиль" };
        create.Click += CreateProfile;
        menu.Items.Add(create);
        CurrentUser.ContextMenu = menu;
        menu.Open(CurrentUser);
    }

    private void SwitchProfile(string id)
    {
        if (id == profileIndex.ActiveId) return;
        if (profileIndex.ActiveId != null && !Persist()) return;
        try
        {
            var path = StorageService.ProfilePath(legacyPath, id);
            if (!File.Exists(path)) throw new InvalidDataException("Файл профиля не найден.");
            var loaded = StorageService.Load(path);
            var previous = profileIndex.ActiveId;
            profileIndex.ActiveId = id;
            try { StorageService.SaveProfiles(profileIndex, legacyPath); }
            catch { profileIndex.ActiveId = previous; throw; }
            statePath = path;
            state = loaded;
            needsRecoveryCopy = false;
            ResetUserView("Home");
        }
        catch (Exception ex) when (IsDataError(ex))
        { Notify("Не удалось открыть профиль. " + ex.Message, persistent: true); }
    }

    private void ResetUserView(string page)
    {
        history.Clear();
        questions = [];
        answers = [];
        rejected = [];
        question = 0;
        ClearOptions();
        RefreshCurrentUser();
        ShowPage(new(page));
    }

    private async void CreateProfile(object? sender, RoutedEventArgs e) => await CreateProfileCore();

    private async Task CreateProfileCore()
    {
        var name = await AskName("Новый профиль", "");
        if (name == null) return;
        if (profileIndex.ActiveId != null && !Persist()) return;
        try
        {
            var profile = new LocalProfile(Guid.NewGuid().ToString("N"), name);
            var path = StorageService.ProfilePath(legacyPath, profile.Id);
            StorageService.Save(new UserState(), path);
            var previous = profileIndex.ActiveId;
            profileIndex.Profiles.Add(profile);
            profileIndex.ActiveId = profile.Id;
            try { StorageService.SaveProfiles(profileIndex, legacyPath); }
            catch { profileIndex.Profiles.Remove(profile); profileIndex.ActiveId = previous; throw; }
            statePath = path;
            state = new UserState();
            needsRecoveryCopy = false;
            ResetUserView("Profile");
            Notify("Профиль создан. Пройдите визуальный тест, чтобы получить подборку.");
        }
        catch (Exception ex) when (IsDataError(ex))
        { Notify("Не удалось создать профиль. " + ex.Message, persistent: true); }
    }

    private async void RenameProfile(object? sender, RoutedEventArgs e)
    {
        var currentProfile = profileIndex.Profiles.FirstOrDefault(p => p.Id == profileIndex.ActiveId);
        if (currentProfile == null) return;
        var name = await AskName("Переименовать профиль", currentProfile.Name);
        if (name == null) return;
        var position = profileIndex.Profiles.IndexOf(currentProfile);
        profileIndex.Profiles[position] = currentProfile with { Name = name };
        try { StorageService.SaveProfiles(profileIndex, legacyPath); RefreshCurrentUser(); Notify("Профиль переименован."); }
        catch (Exception ex) when (IsDataError(ex))
        { profileIndex.Profiles[position] = currentProfile; Notify("Не удалось переименовать профиль. " + ex.Message, persistent: true); }
    }

    private async void DeleteProfile(object? sender, RoutedEventArgs e)
    {
        var currentProfile = profileIndex.Profiles.FirstOrDefault(p => p.Id == profileIndex.ActiveId);
        if (currentProfile == null || !await ConfirmDelete(currentProfile.Name)) return;
        try
        {
            var remaining = profileIndex.Profiles.Where(p => p.Id != currentProfile.Id).ToList();
            var next = remaining.FirstOrDefault();
            var nextPath = next == null ? null : StorageService.ProfilePath(legacyPath, next.Id);
            if (nextPath != null && !File.Exists(nextPath)) throw new InvalidDataException("Файл следующего профиля не найден.");
            var loaded = nextPath == null ? new UserState() : StorageService.Load(nextPath);
            var previous = profileIndex.Profiles;
            profileIndex.Profiles = remaining;
            profileIndex.ActiveId = next?.Id;
            try { StorageService.SaveProfiles(profileIndex, legacyPath); }
            catch { profileIndex.Profiles = previous; profileIndex.ActiveId = currentProfile.Id; throw; }
            var oldPath = statePath;
            statePath = nextPath ?? legacyPath;
            state = loaded;
            ResetUserView(next == null ? "Profile" : "Home");
            File.Delete(oldPath);
            if (next == null) await CreateProfileCore();
            else Notify("Профиль удалён.");
        }
        catch (Exception ex) when (IsDataError(ex))
        { Notify("Не удалось удалить профиль. " + ex.Message, persistent: true); }
    }

    private async Task<string?> AskName(string title, string initial)
    {
        var dialog = new Window { Title = title, Width = 360, Height = 190, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var input = new TextBox { Text = initial, Watermark = "Имя пользователя" };
        var error = new TextBlock { Text = "Введите имя.", IsVisible = false };
        var create = new Button { Content = title == "Новый профиль" ? "Создать" : "Сохранить" };
        var cancel = new Button { Content = "Отмена" };
        create.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) { error.IsVisible = true; return; }
            dialog.Close(input.Text.Trim());
        };
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.Content = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 12,
            Children = { input, error, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { create, cancel } } } };
        return await dialog.ShowDialog<string?>(this);
    }

    private async Task<bool> ConfirmDelete(string name)
    {
        var dialog = new Window { Title = "Удалить профиль", Width = 390, Height = 170, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var remove = new Button { Content = "Удалить" };
        var cancel = new Button { Content = "Отмена" };
        remove.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        dialog.Content = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 14,
            Children = { new TextBlock { Text = $"Удалить профиль «{name}» и его данные?" },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { remove, cancel } } } };
        return await dialog.ShowDialog<bool>(this);
    }
}
