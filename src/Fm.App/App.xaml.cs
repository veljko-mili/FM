using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace Fm.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Datumi i brojevi u srpskom formatu (npr. 09.12.2026., 1.234,56)
        var culture = new CultureInfo("sr-Latn-RS");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Greška", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
