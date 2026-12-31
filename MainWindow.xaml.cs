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
    private readonly RibbonGroup[] _overviewGroups;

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
        InitializeTray();
        WindowPlacement.Track(this, "Main");
        _expanded.UnionWith((ViewState.Get("ExpandedJobs") ?? "").Split(',').Select(t => Guid.TryParse(t, out var id) ? id : Guid.Empty));
        // A job keeps the lines below it, and they keep their job.
        JobsFilter.Group = row => row switch { JobRow job => job.Job.Id, VerifyRow check => check.Verify.JobId, UploadRow upload => upload.Task.JobId, _ => row };

        AppCommand newJob = new("CommandNewJob", "IconNewJob", NewJob) { MenuTextKey = "MenuNewJob" },
            newVerify = new("CommandNewVerify", "IconVerify", NewVerify, () => _data!.Jobs.Count > 0) { MenuTextKey = "MenuNewVerify" },
            // One command everywhere; what it starts with depends on the view.
            restore = new("CommandRestore", "IconRestore", NewRestore, () => CanRestore),
            edit = new("CommandEdit", "IconEdit", EditJob, () => CanChange),
            copy = new("CommandCopy", "IconCopy", CopyJob, () => SelectedJob is not null),
            delete = new("CommandDelete", "IconDelete", DeleteJob, () => CanDelete),
            run = new("CommandRunNow", "IconRun", RunJob, () => CanRun),
            cancel = new("CommandCancel", "IconStop", CancelRun, () => CanCancel);
        var newJobs = new RibbonGroup("GroupNewJob", [newJob, restore, newVerify]);
        _jobGroups = [newJobs, new("GroupJobs", [edit, copy, delete, run, cancel])];
        // ANCHOR JOB_MENU: the same commands, first what concerns the selected job, new jobs last.
        RibbonGroup[] jobMenu = [new("", [run, cancel]), new("", [edit, copy, delete]), new("", [restore]), new("", [newJob, newVerify])];
        _historyGroups = HistoryGroups(this, () => SelectedHistories, () => { });

        _overviewGroups = [newJobs, .. _historyGroups];
        // Same grouping as in the job monitor, so the icons keep their place when switching.
        _storageGroups =
        [
            new("GroupConfigure", [new("CommandAddStorage", "IconAddStorage", AddStorage)]),
            new("GroupStorage", [new("CommandEdit", "IconEdit", EditSelectedStorage, () => _openStorage is null && SelectedStorage is not null),
                new("CommandRemove", "IconDelete", RemoveStorage, () => _openStorage is null && SelectedStorages.Count > 0),
                new("CommandInventory", "IconDrive", InventoryStorage, () => _openStorage is null && SelectedStorage is not null && !_runner.IsBusy)]),
            new("GroupRestore", [restore]),
            new("GroupSets", [new("CommandExpire", "IconExpire", Expire, () => CanExpire),
                new("CommandContents", "IconLog", ShowContents, () => CanShowContents)]),
        ];

        // Only in the context menus; they are refreshed like the ribbon commands.
        RibbonGroup entryHistory = new("", [new("CommandJobHistory", "IconLog", ShowEntryHistory, () => SelectedHistory is not null)]),
            jobHistory = new("", [new("CommandJobHistory", "IconLog", ShowJobHistory, () => SingleJobRow is not null)]),
            keeping = new("", [new("CommandKeep", "IconStatusHeld", () => KeepSets(true), () => CanKeep(true)),
                new("CommandUnkeep", "IconStop", () => KeepSets(false), () => CanKeep(false)), new("CommandComment", "IconEdit", CommentSet, () => CanComment)]);
        RibbonGroup weekHistory = new("", [new("CommandJobHistory", "IconLog", ShowWeekHistory, () => Week.SelectedItems.Count == 1)]);
        _menuGroups = [entryHistory, jobHistory, keeping, weekHistory];
        Week.ContextMenu = BuildContextMenu([weekHistory]);
        Jobs.ContextMenu = BuildContextMenu([.. jobMenu, jobHistory]);
        Histories.ContextMenu = BuildContextMenu([.. _historyGroups, entryHistory]);
        OneTimeJobs.ContextMenu = BuildContextMenu([.. _historyGroups, entryHistory]);
        DayRuns.ContextMenu = BuildContextMenu([.. _historyGroups, entryHistory]);
        Storages.ContextMenu = BuildContextMenu(_storageGroups.Take(3));
        Sets.ContextMenu = BuildContextMenu([.. _storageGroups.Skip(2), keeping]);

        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        L.LanguageChanged += (_, _) => { UpdateTexts(); ShowJobs(); ShowHistory(); ShowStorages(); ShowSets(); };
        UpdateTexts();
        ShowTab();
        InitializeVerify(AppFolders.Resolve(folders.Settings));
        InitializeUploads(AppFolders.Resolve(folders.Settings));
        InitializeRuns();
        LogWindow.FindJob = JobForLog;
        LogWindow.FindSets = SetsForLog;
        ShowJobs();
        ShowStorages();
        RestoreView();
    }

    // Where the program was left, see VIEW_STATE.
    private void RestoreView()
    {
        var storage = _data.Storages.FirstOrDefault(s => s.Id.ToString() == ViewState.Get("OpenStorage"));
        var tab = ViewState.Get("MainTab");
        if (tab == nameof(OverviewTab)) OverviewTab.IsChecked = true;
        else if (tab == nameof(StorageTab)) StorageTab.IsChecked = true;
        if (storage is not null) OpenSets(storage);
    }

    private void UpdateTexts()
    {
        JobsTitle.Text = Ui.JobsTitle(_data.Jobs.Count + _data.Restores.Count);
        SetEntry(CloseEntry, "MenuClose");
        BuildAppMenu();
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || _storageGroups is null) return;
        ShowTab();
        ViewState.Set("MainTab", ((FrameworkElement)sender).Name);
    }

    private void ShowTab()
    {
        bool storage = StorageTab.IsChecked == true, overview = OverviewTab.IsChecked == true;
        if (storage) ShowStorages();
        OverviewView.Visibility = overview ? Visibility.Visible : Visibility.Collapsed;
        MonitorView.Visibility = storage || overview ? Visibility.Collapsed : Visibility.Visible;
        StorageView.Visibility = storage ? Visibility.Visible : Visibility.Collapsed;
        Ribbon.Children.Clear();
        foreach (var group in storage ? _storageGroups : overview ? _overviewGroups : [.. _jobGroups, .. _historyGroups])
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
                var binding = LocExtension.Create(command.MenuTextKey ?? command.TextKey);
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
        AddGroup("MenuHelpGroup", "IconHelp", ("MenuWiki", () => AboutWindow.Open(this, AboutWindow.HelpUrl)), ("MenuAbout", ShowAbout));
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


    private void OnClose(object sender, RoutedEventArgs e) => ExitApp();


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
