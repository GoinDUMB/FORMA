using Avalonia.Controls;
using Avalonia.Interactivity;
using Fashion.Core;

namespace Fashion.App;

public partial class MainWindow
{
    private sealed class LookSession(LookOptions options, List<Outfit> looks)
    {
        public LookOptions Options { get; } = options;
        public List<Outfit> Looks { get; set; } = looks;
        public HashSet<string> Seen { get; } = looks.Select(look => look.CompositionKey).ToHashSet();
        public string? Feedback { get; set; }
    }

    private LookOptions CurrentLookOptions() => new(Choice(Mood), Choice(Season), Choice(Occasion));

    private void ApplyLookOptions(LookOptions options)
    {
        ready = false;
        Mood.SelectedIndex = Array.IndexOf(Vocabulary.Moods, options.Mood) + 1;
        Season.SelectedIndex = Array.IndexOf(Vocabulary.Seasons, options.Season) + 1;
        Occasion.SelectedIndex = Array.IndexOf(Vocabulary.Occasions, options.Occasion) + 1;
        ready = true;
    }

    private void ClearOptions() => ApplyLookOptions(new());

    private void PairItem(object? sender, RoutedEventArgs e)
    {
        ClearOptions();
        Push(new("Looks", Anchor: current.Item));
    }

    private void ClearAnchor(object? sender, RoutedEventArgs e)
    {
        current = new("Looks");
        RenderLooks();
    }

    private void OptionsChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!ready || current.Page != "Looks" || current.Session?.Options == CurrentLookOptions()) return;
        current = current with { Session = null };
        RenderLooks();
    }

    private void RenderLooks()
    {
        var anchor = current.Anchor;
        var session = current.Session;
        if (session == null)
        {
            var options = CurrentLookOptions();
            session = new(options, OutfitService.Build(catalog, state, options, anchor));
            current = current with { Session = session };
        }
        else ApplyLookOptions(session.Options);

        AnchorPanel.IsVisible = anchor != null;
        AnchorText.Text = anchor == null ? "" : "Основа · " + anchor.Name;
        MoreLooks.IsVisible = session.Looks.Count > 0;
        LooksFeedback.Text = session.Feedback;
        LooksFeedback.IsVisible = session.Feedback != null;
        LookList.Children.Clear();
        for (int i = 0; i < session.Looks.Count; i++)
        {
            var look = session.Looks[i];
            LookList.Children.Add(CreateLookCard(look, look.Snapshot(), index: i));
        }
        if (session.Looks.Count == 0) LookList.Children.Add(new TextBlock
        {
            Text = "Нет образов для этих условий. Попробуйте выбрать другой сезон или характер."
        });
    }

    private void ShowMoreLooks(object? sender, RoutedEventArgs e)
    {
        if (current.Session is not { } session) return;
        var more = OutfitService.More(catalog, state, session.Options, session.Looks, current.Anchor, session.Seen);
        if (more.Count == 0)
        {
            LooksFeedback.Text = session.Feedback = "Новых вариантов пока нет. Попробуйте изменить условия.";
            LooksFeedback.IsVisible = true;
            return;
        }

        session.Looks = more;
        session.Seen.UnionWith(more.Select(look => look.CompositionKey));
        session.Feedback = "Подборка обновлена.";
        RenderLooks();
    }

    private void ReplaceLookItem(int index, LookCard card, Product item)
    {
        if (current.Session is not { } session) return;
        var others = session.Looks.Where((_, i) => i != index).Select(look => look.CompositionKey).ToHashSet();
        var updated = OutfitService.Replace(catalog, state, session.Options,
            session.Looks[index], item, current.Anchor, others);
        if (updated == null)
        {
            card.ShowFeedback("Подходящей замены для этой вещи нет.");
            return;
        }

        session.Looks[index] = updated;
        session.Seen.Add(updated.CompositionKey);
        var updatedCard = CreateLookCard(updated, updated.Snapshot(), index: index);
        LookList.Children[index] = updatedCard;
        string replacement = updated.Items.First(p => p.Role == item.Role).Name;
        updatedCard.ShowFeedback($"Теперь в образе {replacement}.");
        updatedCard.FocusReplacement();
    }

    private void RemoveLookItem(int index, LookCard card, Product item)
    {
        if (current.Session is not { } session) return;
        var updated = OutfitService.RemoveOptional(session.Looks[index], item, current.Anchor, session.Options);
        if (updated == null) { card.ShowFeedback("Эту вещь нужно оставить в образе."); return; }
        session.Looks[index] = updated;
        session.Seen.Add(updated.CompositionKey);
        var updatedCard = CreateLookCard(updated, updated.Snapshot(), index: index);
        LookList.Children[index] = updatedCard;
        updatedCard.ShowFeedback($"{item.Name} убрана из образа.");
    }

    private LookCard CreateLookCard(Outfit look, SavedLook snapshot, int absent = 0, int? index = null)
    {
        var ids = snapshot.ProductIds.ToHashSet();
        SavedLook? FindSaved() => state.Looks.FirstOrDefault(saved => ids.SetEquals(saved.ProductIds));
        return new LookCard(look, index.HasValue ? current.Anchor : null, FindSaved() != null, OpenItem, card =>
        {
            var existing = FindSaved();
            if (existing == null) state.Looks.Add(snapshot);
            else state.Looks.Remove(existing);
            Persist();
            if (current.Page == "Saved") RenderSaved();
            else card.ShowSaved(existing == null);
        }, index is int slot ? (card, product) => ReplaceLookItem(slot, card, product) : null,
           index is int removeSlot ? (card, product) => RemoveLookItem(removeSlot, card, product) : null, absent);
    }
}
