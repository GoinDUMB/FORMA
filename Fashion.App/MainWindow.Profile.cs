using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Fashion.Core;

namespace Fashion.App;

public partial class MainWindow
{
    private bool needsRecoveryCopy;
    private static readonly FilePickerFileType JsonFile = new("Профиль JSON") { Patterns = ["*.json"] };

    private void StartQuiz(object? sender, RoutedEventArgs e)
    {
        questions = RecommendationService.TestSet(catalog, state.NextTest);
        if (questions.Count == 0) { Notify("Для теста нужны вещи в каталоге.", persistent: true); return; }
        answers = new();
        rejected = new();
        question = 0;
        Push(new("Quiz"));
    }
    private void RenderQuestion()
    {
        QuizPosition.Text = $"ВИЗУАЛЬНЫЙ ТЕСТ  /  {question + 1:00} ИЗ {questions.Count:00}";
        QuizProgress.Maximum = questions.Count;
        QuizProgress.Value = question + 1;
        QuizArt.Show(questions[question]);
    }
    private void Answer(object? sender, RoutedEventArgs e)
    {
        if (current.Page != "Quiz" || sender is not Button { Tag: string tag } || !int.TryParse(tag, out int vote)) return;
        RecommendationService.Vote(answers, questions[question], vote);
        if (vote < 0) rejected.Add(questions[question].Id);
        question++;
        if (question < questions.Count) { RenderQuestion(); return; }
        RecommendationService.FinishTest(state, answers, rejected);
        bool saved = Persist();
        history.Clear();
        ShowPage(new("Home"));
        if (saved) Notify("Тест завершён. Подборка обновлена.");
    }
    private void RenderProfile()
    {
        ProfileIntro.Text = !state.TestCompleted ? "Пройдите визуальный тест, чтобы определить предпочтения."
            : state.Preferences.Count == 0 && state.Weights.Count == 0 ? "Тест завершён. Предпочтения пока не определены."
            : "Здесь показаны признаки, которые чаще нравились или не нравились вам в тесте.";
        RenderPreferenceGroup(StylePrefs, "tag:");
        RenderPreferenceGroup(ColorPrefs, "color:");
        RenderPreferenceGroup(ShapePrefs, "shape:");
        RenderPreferenceGroup(ExpressionPrefs, "expression:");
        WeightList.Children.Clear();
        foreach (var pair in state.Preferences.OrderByDescending(p => Math.Abs(RecommendationService.PreferenceValue(p.Value))))
        {
            AddPreference(WeightList, $"{PreferenceLabel(pair.Key)}  {RecommendationService.PreferenceValue(pair.Value):+0.00;-0.00;0.00}");
        }
        if (state.Preferences.Count == 0)
            foreach (var pair in state.Weights.OrderByDescending(p => Math.Abs(p.Value)))
                AddPreference(WeightList, $"{Vocabulary.Tags[pair.Key]}  {pair.Value:+0;-0;0}");
        if (WeightList.Children.Count == 0) WeightList.Children.Add(new TextBlock { Text = "Оценок пока нет." });
        Retake.IsEnabled = catalog.Count > 0;
        Retake.Content = state.TestCompleted ? "Пройти тест заново" : "Пройти визуальный тест";
    }

    private static string PreferenceLabel(string key) => key.StartsWith("tag:")
        ? Vocabulary.Tags.GetValueOrDefault(key[4..], key[4..])
        : key.StartsWith("color:") ? key[6..]
        : key.StartsWith("shape:") ? key[6..]
        : key switch { "expression:1" => "спокойные вещи", "expression:2" => "умеренные акценты",
            "expression:3" => "выразительные вещи", _ => key };

    private static void AddPreference(WrapPanel panel, string value) => panel.Children.Add(new Border
    {
        BorderThickness = new Thickness(1), BorderBrush = Brushes.LightGray,
        Padding = new Thickness(9, 5), Margin = new Thickness(0, 0, 6, 6),
        Child = new TextBlock { Text = value }
    });

    private void RenderPreferenceGroup(WrapPanel panel, string prefix)
    {
        panel.Children.Clear();
        var values = state.Preferences.Where(p => p.Key.StartsWith(prefix))
            .Select(p => (Label: PreferenceLabel(p.Key), Value: RecommendationService.PreferenceValue(p.Value))).ToList();
        if (prefix == "tag:" && values.Count == 0)
            values = state.Weights.Select(p => (Label: Vocabulary.Tags[p.Key], Value: Math.Clamp(p.Value / 6.0, -1, 1))).ToList();
        foreach (var item in values.Where(p => p.Value > 0.1).OrderByDescending(p => p.Value).Take(4))
            AddPreference(panel, "Нравится · " + item.Label);
        foreach (var item in values.Where(p => p.Value < -0.1).OrderBy(p => p.Value).Take(3))
            AddPreference(panel, "Не нравится · " + item.Label);
        if (panel.Children.Count == 0) panel.Children.Add(new TextBlock { Text = "Пока нет выраженных предпочтений." });
    }
    private void AskReset(object? sender, RoutedEventArgs e) => ResetPrompt.IsVisible = true;
    private void CancelReset(object? sender, RoutedEventArgs e) => ResetPrompt.IsVisible = false;
    private void ConfirmReset(object? sender, RoutedEventArgs e)
    {
        state.TestCompleted = false;
        state.Weights.Clear();
        state.Preferences.Clear();
        state.DislikedIds.Clear();
        ResetPrompt.IsVisible = false;
        if (Persist()) Notify("Предпочтения сброшены.");
        RenderProfile();
    }

    private void SaveLocal(UserState value)
    {
        if (profileIndex.ActiveId == null) throw new InvalidDataException("Сначала создайте профиль.");
        if (needsRecoveryCopy && File.Exists(statePath))
        {
            File.Copy(statePath, statePath + $".{Guid.NewGuid():N}.bak");
            needsRecoveryCopy = false;
        }
        StorageService.Save(value, statePath);
    }
    private bool Persist()
    {
        try { SaveLocal(state); return true; }
        catch (Exception e) when (IsDataError(e))
        { Notify("Изменения в памяти. Записать профиль не удалось. " + e.Message, persistent: true); return false; }
    }
    private async void ExportState(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Экспорт профиля", SuggestedFileName = "forma-profile.json",
                DefaultExtension = "json", FileTypeChoices = [JsonFile], ShowOverwritePrompt = true
            });
            if (file == null) return;
            using (file)
            {
                if (file.TryGetLocalPath() is string path) StorageService.Save(state, path);
                else
                {
                    await using var stream = await file.OpenWriteAsync();
                    if (stream.CanSeek) stream.SetLength(0);
                    StorageService.WriteState(state, stream);
                }
            }
            Notify("Копия профиля сохранена.");
        }
        catch (Exception ex) when (IsDataError(ex)) { Notify("Экспорт не выполнен. " + ex.Message, persistent: true); }
    }
    private async void ImportState(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Импорт профиля", AllowMultiple = false, FileTypeFilter = [JsonFile]
            });
            if (files.Count == 0) return;
            UserState imported;
            using (var file = files[0])
            await using (var stream = await file.OpenReadAsync())
                imported = StorageService.ReadState(stream);
            SaveLocal(imported);
            state = imported;
            RenderProfile();
            Notify("Профиль загружен.");
        }
        catch (Exception ex) when (IsDataError(ex)) { Notify("Импорт не выполнен. " + ex.Message, persistent: true); }
    }
}
