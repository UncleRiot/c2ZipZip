using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class MainWindow : Window
{
    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly RibbonGroup[] _jobGroups;
    private readonly RibbonGroup[] _historyGroups;
    private readonly RibbonGroup[] _storageGroups;

    private readonly DataStore _dataStore;
    private readonly BackupData _data;

    private readonly JobRunner _runner;

    private readonly AppFolders _folders;

    public MainWindow(SettingsStore store, AppSettings settings, AppFolders folders, DataStore dataStore, BackupData data, JobRunner runner)
    {
        _store = store;
        _settings = settings;
        _dataStore = dataStore;
        _data = data;
        _runner = runner;
        _folders = folders;
        InitializeComponent();

        _jobGroups =
        [
            new("GroupBackups", [new("CommandNewJob", "IconNewJob", NewJob)]),
            new("GroupJobs", [new("CommandEdit", "IconEdit", EditJob, () => CanChange),
                new("CommandCopy", "IconCopy", CopyJob, () => SelectedJob is not null),
                new("CommandDelete", "IconDelete", DeleteJob, () => CanChange),
                new("CommandRunNow", "IconRun", RunJob, () => CanRun), new("CommandCancel", "IconStop", CancelRun, () => CanCancel)]),
        ];
        _historyGroups = [new("GroupHistory", [new("CommandViewLog", "IconLog", ViewLog, () => HasFinishedHistory),
            new("CommandDelete", "IconDelete", DeleteHistory, () => HasFinishedHistory)])];
        // Same grouping as in the job monitor, so the icons keep their place when switching.
        _storageGroups =
        [
            new("GroupConfigure", [new("CommandAddStorage", "IconAddStorage", AddStorage)]),
            new("GroupStorage", [new("CommandEdit", "IconEdit", EditSelectedStorage, () => _openStorage is null && SelectedStorage is not null),
                new("CommandRemove", "IconDelete", RemoveStorage, () => _openStorage is null && SelectedStorage is not null),
                new("CommandInventory", "IconDrive", InventoryStorage, () => _openStorage is null && SelectedStorage is not null && !_runner.IsBusy)]),
            new("GroupSets", [new("CommandExpire", "IconExpire", Expire, () => CanExpire),
                new("CommandContents", "IconLog", ShowContents, () => CanShowContents)]),
        ];

        Jobs.ContextMenu = BuildContextMenu(_jobGroups);
        Histories.ContextMenu = BuildContextMenu(_historyGroups);
        Storages.ContextMenu = BuildContextMenu(_storageGroups.Take(2));
        Sets.ContextMenu = BuildContextMenu(_storageGroups.Skip(2));

        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        L.LanguageChanged += (_, _) => { UpdateTexts(); ShowJobs(); ShowHistory(); ShowStorages(); ShowSets(); };
        UpdateTexts();
        ShowTab();
        InitializeUploads(AppFolders.Resolve(folders.Settings));
        InitializeRuns();
        LogWindow.FindJob = JobForLog;
        ShowJobs();
        ShowStorages();
    }

    private void UpdateTexts()
    {
        JobsTitle.Text = Ui.JobsTitle(_data.Jobs.Count);
        SetEntry(CloseEntry, "MenuClose");
        BuildAppMenu();
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && _storageGroups is not null) ShowTab();
    }

    private void ShowTab()
    {
        bool storage = StorageTab.IsChecked == true;
        if (storage) ShowStorages();
        MonitorView.Visibility = storage ? Visibility.Collapsed : Visibility.Visible;
        StorageView.Visibility = storage ? Visibility.Visible : Visibility.Collapsed;
        Ribbon.Children.Clear();
        foreach (var group in storage ? _storageGroups : [.. _jobGroups, .. _historyGroups])
            Ribbon.Children.Add(BuildRibbonGroup(group));
    }

    // ANCHOR RIBBON_GROUP: commands in a row, caption below, separator on the right.
    private FrameworkElement BuildRibbonGroup(RibbonGroup group)
    {
        var commands = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var command in group.Commands)
        {
            var icon = new Image { Source = command.Icon, Width = 28, Height = 28 };
            var text = new TextBlock { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
            text.SetBinding(TextBlock.TextProperty, LocExtension.Create(command.TextKey));
            var button = new Button
            {
                Command = command,
                Width = (double)FindResource("RibbonButtonWidth"),
                Style = (Style)FindResource("FlatButton"),
                Content = new StackPanel { Children = { icon, text } },
            };
            var name = LocExtension.Create(command.TextKey);
            name.Converter = SingleLine.Instance;
            button.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, name);
            commands.Children.Add(button);
        }

        var caption = new TextBlock { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        caption.SetBinding(TextBlock.TextProperty, LocExtension.Create(group.CaptionKey));
        var panel = new DockPanel { Margin = new Thickness(4, 3, 4, 3) };
        DockPanel.SetDock(caption, Dock.Bottom);
        panel.Children.Add(caption);
        panel.Children.Add(commands);

        var border = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = panel };
        border.SetResourceReference(Border.BorderBrushProperty, "RibbonLineBrush");
        return border;
    }

    private static ContextMenu BuildContextMenu(IEnumerable<RibbonGroup> groups)
    {
        var menu = new ContextMenu();
        foreach (var group in groups)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            foreach (var command in group.Commands)
            {
                var item = new MenuItem { Command = command, Icon = new Image { Source = command.Icon, Width = 16, Height = 16 } };
                // Ribbon captions use two lines; menu entries use one.
                var binding = LocExtension.Create(command.TextKey);
                binding.Converter = SingleLine.Instance;
                item.SetBinding(HeaderedItemsControl.HeaderProperty, binding);
                menu.Items.Add(item);
            }
        }
        return menu;
    }

    // ANCHOR APP_MENU_ENTRIES
    private void BuildAppMenu()
    {
        MenuGroups.Children.Clear();
        MenuCommands.Children.Clear();
        AddGroup("MenuSettingsGroup", "IconSettings", ("MenuSettings", ShowSettings), ("MenuProfiles", ShowProfiles),
            ("MenuExport", ExportSettings), ("MenuImport", ImportSettings));
        AddGroup("MenuHelpGroup", "IconHelp", ("MenuAbout", ShowAbout));
    }

    private void AddGroup(string textKey, string iconKey, params (string TextKey, Action Run)[] entries)
    {
        var button = new Button { Style = (Style)FindResource("FlatButton"), Tag = iconKey };
        SetEntry(button, textKey, hasCommands: true);
        void Open()
        {
            MenuCommands.Children.Clear();
            foreach (var entry in entries)
            {
                var command = new Button
                {
                    Content = L.Text(entry.TextKey),
                    Style = (Style)FindResource("FlatButton"),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(14, 7, 14, 7),
                };
                command.Click += (_, _) => { AppMenu.IsOpen = false; entry.Run(); };
                MenuCommands.Children.Add(command);
            }
        }
        button.MouseEnter += (_, _) => Open();
        button.Click += (_, _) => Open();
        MenuGroups.Children.Add(button);
    }

    private void SetEntry(Button button, string textKey, bool hasCommands = false)
    {
        var row = new DockPanel { LastChildFill = false, Width = 270 };
        if (hasCommands)
        {
            var arrow = new TextBlock { Text = "▸", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(arrow);
        }
        row.Children.Add(new Image { Source = (ImageSource)FindResource((string)button.Tag), Width = 32, Height = 32 });
        row.Children.Add(new TextBlock { Text = L.Text(textKey), FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        button.Content = row;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(8, 9, 8, 9);
    }


    private void OnClose(object sender, RoutedEventArgs e) => Close();


    private void ShowAbout() => new AboutWindow { Owner = this }.ShowDialog();

    private sealed class SingleLine : IValueConverter
    {
        public static SingleLine Instance { get; } = new();
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            ((string)value).Replace('\n', ' ');
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Binding.DoNothing;
    }
}
