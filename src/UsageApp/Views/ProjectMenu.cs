using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Config;
using UsageCore.Model;
using UsageCore.View;

namespace UsageApp.Views;

/// <summary>A project's ⋯ menu, the same on its card and on its own page.</summary>
/// <param name="rebuild">Redraws the page after a change that needs no parse (colour, hidden).</param>
/// <param name="merged">Told the target's id once the project is merged into it, for a page about to lose its project.</param>
public sealed class ProjectMenu(PageContext ctx, Action rebuild, Action<string>? merged = null)
{
    /// <summary>
    /// The project's options: its colour, its name, merging it into another project
    /// (and separating what was merged into it), hiding it from the Projects list (a
    /// view preference - its spend still counts everywhere), and its logo.
    /// </summary>
    /// <param name="own">The merges and names set in the app, which are the
    /// ones it can undo; <c>projects.json</c>'s are edited there.</param>
    public Button Create(ProviderMeta meta, ProjectSummary project, bool isHidden, (string Hex, ProjectColorSource Source) color,
        List<ProjectSummary> all, ProjectConfig own, bool onPage = false)
    {
        var dots = new FontIcon { Glyph = "", FontSize = 14, Foreground = OnyxTheme.TextFaintBrush };
        // The page's own button is outlined; one of many on the cards is plain
        // (rulebook: ui, "Navigation" 11).
        var button = onPage ? Parts.PageButton("\uE712", $"Options for {project.Name}") : new Button
        {
            Content = dots,
            Width = 30,
            Height = 26,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.TransparentBrush,
            CornerRadius = new CornerRadius(7),
        };
        if (!onPage)
        {
            OnyxCursor.Hand(button);
            button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
            button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.BorderStrongBrush;
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Options for {project.Name}");

        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var recolour = new MenuFlyoutItem { Text = "Change colour…", Icon = new FontIcon { Glyph = "\uE790", Foreground = new SolidColorBrush(AgentTheme.Stored(color.Hex)) } };
        Ui.SetTip(recolour, "How it is drawn in the charts. " + SourceNote(color.Source));
        // After the menu has closed: a flyout cannot open from inside another's Click.
        recolour.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => ColorEditor(meta, project, color).ShowAt(button));
        flyout.Items.Add(recolour);
        var rename = new MenuFlyoutItem { Text = "Rename…", Icon = new FontIcon { Glyph = "\uE8AC" } };
        Ui.SetTip(rename, "The name shown in this app. Nothing on disk is renamed.");
        rename.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => RenameEditor(meta, project, own).ShowAt(button));
        flyout.Items.Add(rename);
        var others = all.Where(p => p.Id != project.Id).ToList();
        if (others.Count > 0)
        {
            var mergeInto = new MenuFlyoutItem { Text = "Merge into…", Icon = new FontIcon { Glyph = "\uE71B" } };
            Ui.SetTip(mergeInto, "Counts it as part of another project, under that one's name.");
            mergeInto.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => MergeEditor(meta, project, others).ShowAt(button));
            flyout.Items.Add(mergeInto);
        }
        // Only what the app merged can be separated here.
        var separable = project.MergedFrom.Where(source => own.Merge.ContainsKey(source)).ToList();
        foreach (var source in separable)
        {
            var unmerge = new MenuFlyoutItem
            {
                Text = separable.Count == 1 ? "Unmerge" : $"Unmerge {source}",
                Icon = new FontIcon { Glyph = "\uE8C6" },
            };
            // The combined view merges finished reports, so its merges undo whole;
            // an agent's archive keeps a merged day merged.
            Ui.SetTip(unmerge, meta.IsCombined
                ? $"Lists {source} as a project of its own again."
                : $"Lists {source} as a project of its own again. Days whose transcripts are already gone stay with {project.Name}.");
            unmerge.Click += (_, _) => Guard(() =>
            {
                ProjectSettings.SaveMerge(meta.Id, source, null);
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            });
            flyout.Items.Add(unmerge);
        }
        var hide = new MenuFlyoutItem
        {
            Text = isHidden ? "Show in project list" : "Hide from project list",
            Icon = new FontIcon { Glyph = isHidden ? "" : "" },
        };
        Ui.SetTip(hide, isHidden ? "Lists it again. Nothing else changes." : "Its spend still counts in every total.");
        hide.Click += (_, _) => Guard(() =>
        {
            ctx.State.Hidden.Set(meta.Id, project.Id, !isHidden);
            rebuild();
        });
        flyout.Items.Add(hide);
        flyout.Items.Add(new MenuFlyoutSeparator());
        var setLogo = new MenuFlyoutItem { Text = "Set logo…", Icon = new FontIcon { Glyph = "" } };
        setLogo.Click += async (_, _) => await PickLogo(meta, project);
        flyout.Items.Add(setLogo);
        // In All agents, a logo borrowed from an agent's folder is not this view's to delete.
        if (ctx.Logos.OwnPathFor(meta.Id, project.Name) is not null)
        {
            var remove = new MenuFlyoutItem { Text = "Remove logo", Icon = new FontIcon { Glyph = "" } };
            remove.Click += (_, _) => Guard(() => ctx.Logos.RemoveLogo(meta.Id, project.Name));
            flyout.Items.Add(remove);
        }
        var open = new MenuFlyoutItem { Text = "Open logos folder", Icon = new FontIcon { Glyph = "" } };
        open.Click += (_, _) => Shell.OpenFolder(AppPaths.LogoDir(meta.Id));
        flyout.Items.Add(open);
        button.Flyout = Ui.Menu(flyout);
        return button;
    }

    private static string SourceNote(ProjectColorSource source) => source switch
    {
        ProjectColorSource.Custom => "Chosen by you.",
        ProjectColorSource.Logo => "Taken from its logo.",
        _ => "Picked automatically - it has no logo.",
    };

    /// <summary>
    /// The colour editor: WinUI's own colour picker, which carries a hex field
    /// for entering one exactly, then Save / Reset / Cancel. A save redraws; it
    /// never re-parses, since a colour is a view preference.
    /// </summary>
    private Flyout ColorEditor(ProviderMeta meta, ProjectSummary project, (string Hex, ProjectColorSource Source) color)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 300 };
        root.Children.Add(Ui.Text($"Colour for {project.Name}", TextStyle.Small, 600));
        var picker = new ColorPicker
        {
            Color = AgentTheme.Stored(color.Hex),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorSliderVisible = true,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            ColorSpectrumShape = ColorSpectrumShape.Box,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, $"Colour for {project.Name}");
        root.Children.Add(picker);
        var note = SourceNote(color.Source);
        if (color.Source == ProjectColorSource.Custom) note += " Reset goes back to the logo colour, or an automatic one.";
        root.Children.Add(Ui.Paragraph(note));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var save = Ui.Button("Save", primary: true, padding: new Thickness(13, 6, 13, 6));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(save, "Save colour");
        save.Click += (_, _) =>
        {
            var c = picker.Color;
            flyout.Hide();
            Guard(() =>
            {
                ctx.Colors.Save(meta.Id, project.Id, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
                rebuild();
            });
        };
        actions.Children.Add(save);
        if (color.Source == ProjectColorSource.Custom)
        {
            var reset = Ui.Button("Reset", padding: new Thickness(13, 6, 13, 6));
            reset.Click += (_, _) =>
            {
                flyout.Hide();
                Guard(() =>
                {
                    ctx.Colors.Save(meta.Id, project.Id, null);
                    rebuild();
                });
            };
            actions.Children.Add(reset);
        }
        var cancel = Ui.Button("Cancel", padding: new Thickness(13, 6, 13, 6));
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        root.Children.Add(actions);
        flyout.Content = root;
        return flyout;
    }

    /// <summary>
    /// The project's display name. A label only: the folder, the project's id
    /// and its history stay as they are, and its colour and hidden state are
    /// kept by id, so they survive a rename. Its logo is matched by this name.
    /// </summary>
    private Flyout RenameEditor(ProviderMeta meta, ProjectSummary project, ProjectConfig own)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 340 };
        root.Children.Add(Ui.Text("Display name", TextStyle.Small, 600));
        var box = new TextBox
        {
            Text = project.Name,
            MaxLength = ProjectSettings.MaxNameLength,
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"Display name for {project.Name}");
        root.Children.Add(box);
        root.Children.Add(Ui.Paragraph(
            $"Only this app's label changes - the folder ({project.Cwd ?? project.Id}) is left as it is. Logos are matched by this name."));
        var error = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;

        void Save(string? name)
        {
            try
            {
                ProjectSettings.SaveName(meta.Id, project.Id, name);
                flyout.Hide();
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                error.Text = ex.Message;
                error.Visibility = Visibility.Visible;
            }
        }

        var small = new Thickness(13, 6, 13, 6);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var save = Ui.Button("Save", primary: true, padding: small);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(save, "Save name");
        save.Click += (_, _) => Save(box.Text);
        actions.Children.Add(save);
        if (own.DisplayNames.ContainsKey(project.Id))
        {
            var reset = Ui.Button("Reset", padding: small);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(reset, "Reset name");
            Ui.SetTip(reset, "Goes back to the name taken from its folder.");
            reset.Click += (_, _) => Save(null);
            actions.Children.Add(reset);
        }
        var cancel = Ui.Button("Cancel", padding: small);
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            Save(box.Text);
        };
        root.Children.Add(actions);
        root.Children.Add(error);
        flyout.Content = root;
        flyout.Opened += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        };
        return flyout;
    }

    /// <summary>
    /// Folds this project into another. Its usage, sessions and history join
    /// the target's, under the target's name; no total changes. Undone from the
    /// target's menu.
    /// </summary>
    private Flyout MergeEditor(ProviderMeta meta, ProjectSummary project, List<ProjectSummary> others)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 380 };
        root.Children.Add(Ui.Text($"Merge {project.Name} into", TextStyle.Small, 600));
        var picker = new ComboBox
        {
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "Choose a project",
        };
        OnyxCursor.Hand(picker);
        Ui.Options(picker);
        picker.Resources["ComboBoxDropDownBackground"] = OnyxTheme.PopoverBrush;
        picker.Resources["ComboBoxDropDownBorderBrush"] = OnyxTheme.BorderStrongBrush;
        foreach (var other in others.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // Two projects can share a name; the path tells them apart.
            var item = new StackPanel();
            item.Children.Add(Ui.Text(other.Name, TextStyle.Small, 550, selectable: false));
            var path = Ui.Text(other.Cwd ?? other.Id, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, selectable: false);
            item.Children.Add(path);
            var entry = new ComboBoxItem { Content = item, Tag = other.Id };
            // Faint text is too weak on the hover fill.
            entry.PointerEntered += (_, _) => path.Foreground = OnyxTheme.TextDimBrush;
            entry.PointerExited += (_, _) => path.Foreground = OnyxTheme.TextFaintBrush;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(entry, $"{other.Name}, {other.Cwd ?? other.Id}");
            picker.Items.Add(entry);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, $"Project to merge {project.Name} into");
        root.Children.Add(picker);
        root.Children.Add(Ui.Paragraph(meta.IsCombined
            ? "Its spend, sessions and history become part of the chosen project, under that project's name, in All agents only: each agent's own page is unchanged. Unmerge it from the chosen project's ⋯ menu."
            : "Its spend, sessions and history become part of the chosen project, under that project's name. Totals do not change, and nothing on disk is touched. Unmerge it from the chosen project's ⋯ menu; days whose transcripts are already gone stay merged."));
        var error = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;

        var small = new Thickness(13, 6, 13, 6);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var merge = Ui.Button("Merge", primary: true, padding: small);
        merge.IsEnabled = false;
        picker.SelectionChanged += (_, _) => merge.IsEnabled = picker.SelectedItem is ComboBoxItem;
        merge.Click += (_, _) =>
        {
            if (picker.SelectedItem is not ComboBoxItem { Tag: string target }) return;
            try
            {
                ProjectSettings.SaveMerge(meta.Id, project.Id, target);
                flyout.Hide();
                // Before the report changes: its own page would find it gone.
                merged?.Invoke(target);
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                error.Text = ex.Message;
                error.Visibility = Visibility.Visible;
            }
        };
        actions.Children.Add(merge);
        var cancel = Ui.Button("Cancel", padding: small);
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        root.Children.Add(actions);
        root.Children.Add(error);
        flyout.Content = root;
        return flyout;
    }

    private async Task PickLogo(ProviderMeta meta, ProjectSummary project)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { ViewMode = Windows.Storage.Pickers.PickerViewMode.Thumbnail };
        foreach (var ext in ProjectLogos.Extensions) picker.FileTypeFilter.Add(ext);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(ctx.Window));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        Guard(() => ctx.Logos.SetLogo(meta.Id, project.Name, file.Path));
    }

    /// <summary>Runs a save, and says so if it fails.</summary>
    public void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _ = Shell.ShowMessage(ctx.Window, "Could not save", ex.Message);
        }
    }
}
