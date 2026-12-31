using System.Windows;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR CATALOG_VIEW: what one backup set contains. Read only.
public partial class CatalogWindow : Window
{
    public sealed class Node(string name, string iconKey)
    {
        private readonly Dictionary<string, Node> _folders = new(StringComparer.OrdinalIgnoreCase);
        public string Name => name;
        public ImageSource Icon => Images.Get(iconKey);
        public bool IsExpanded { get; set; }
        public bool IsSelected { get; set; }
        public IEnumerable<Node> Folders => _folders.Values.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        public List<Item> Files { get; } = [];

        public Node Folder(string folder, string icon)
        {
            if (!_folders.TryGetValue(folder, out var node)) _folders.Add(folder, node = new Node(folder, icon));
            return node;
        }
    }

    public sealed record Item(string Name, ImageSource Icon, long? Bytes, DateTime? Modified, bool OnlyInTarget = false)
    {
        public string Size => Bytes is { } bytes ? Ui.Size(bytes) : "";
        public string ModifiedText => Modified?.ToString("g") ?? "";
    }

    public CatalogWindow(string catalogFolder, SetRow set)
    {
        InitializeComponent();
        WindowPlacement.Track(this, "Catalog");
        Ui.Prepare(this);
        var root = new Node("", "IconFolder");
        int count = 0, only = 0;
        using (var catalog = new Catalog(Path.Combine(catalogFolder, set.Set.JobId + ".db")))
        {
            var gone = set.Set.Type == RunType.Mirror ? catalog.Deleted(set.Set.RunId) : [];
            foreach (var (path, state) in catalog.Files(set.Set.RunId))
            {
                string[] parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
                var node = root;
                for (int i = 0; i < parts.Length - 1; i++) node = node.Folder(parts[i], i == 0 && parts[i].EndsWith(':') ? "IconDrive" : "IconFolder");
                node.Files.Add(new(parts[^1], Images.Get("IconFile"), state.Size, new DateTime(state.ModifiedTicks, DateTimeKind.Utc).ToLocalTime(), gone.Contains(path)));
                count++;
                if (gone.Contains(path)) only++;
            }
        }
        Header.Text = L.Text("CatalogHeader", set.Job, set.Method, set.StartText, count) + (only > 0 ? " · " + L.Text("CatalogOnlyTarget", only) : "");
        // Open down to the first folder that holds files or offers a choice.
        if (root.Folders.FirstOrDefault() is { } start)
        {
            while (start.Files.Count == 0 && start.Folders.Count() == 1) { start.IsExpanded = true; start = start.Folders.First(); }
            start.IsExpanded = start.IsSelected = true;
        }
        Tree.ItemsSource = root.Folders.ToList();
    }

    private void OnFolderSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not Node node) { Contents.ItemsSource = null; return; }
        Contents.ItemsSource = node.Folders.Select(f => new Item(f.Name, f.Icon, null, null))
            .Concat(node.Files.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();
    }
}
