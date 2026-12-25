using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR LOCALIZATION_XAML: all views bind to the same live Core catalog.
[MarkupExtensionReturnType(typeof(object))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension() { }
    public LocExtension(string key) => Key = key;
    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;
    public override object ProvideValue(IServiceProvider serviceProvider) => Create(Key).ProvideValue(serviceProvider);

    public static Binding Create(string key) =>
        new($"[{key}]") { Source = LiveCatalog.Instance, Mode = BindingMode.OneWay };

    private sealed class LiveCatalog : INotifyPropertyChanged
    {
        public static LiveCatalog Instance { get; } = new();
        private LiveCatalog() => L.LanguageChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        public string this[string key] => L.Text(key);
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
