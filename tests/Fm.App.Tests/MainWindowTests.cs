using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fm.App;
using Fm.App.ViewModels;
using Fm.App.Views;
using Fm.Core;

/// <summary>
/// Pokreće pravi WPF prozor (bez korisnika): proverava da se XAML, dijalozi i 3D model učitavaju
/// i pravi snimke ekrana u TestResults/screenshots.
/// </summary>
public class MainWindowTests
{
    private static string? SamplePath()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            var p = Path.Combine(dir, "tests", "data", "AC20-FZK-Haus.ifc");
            if (File.Exists(p)) return p;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private static string ScreenshotDir()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FmOdrzavanje.sln"))) dir = Path.GetDirectoryName(dir);
        var target = Path.Combine(dir ?? Path.GetTempPath(), "TestResults", "screenshots");
        Directory.CreateDirectory(target);
        return target;
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            // Kao u pravom programu: async nastavci se vraćaju u UI nit
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try { action(); }
            catch (Exception ex) { error = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        if (!t.Join(TimeSpan.FromMinutes(5))) throw new TimeoutException("UI test je trajao predugo.");
        if (error is not null) throw new Exception("UI test nije prošao", error);
    }

    /// <summary>Obrađuje UI događaje dok uslov ne postane tačan.</summary>
    private static void PumpUntil(Func<bool> condition, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException("Uslov nije ispunjen na vreme.");
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
    }

    private static void Pump(int ms = 300)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        PumpUntil(() => DateTime.UtcNow >= until, TimeSpan.FromSeconds(30));
    }

    private static void Screenshot(FrameworkElement element, string name)
    {
        element.UpdateLayout();
        var w = (int)Math.Max(1, element.ActualWidth);
        var h = (int)Math.Max(1, element.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(Path.Combine(ScreenshotDir(), name + ".png"));
        enc.Save(fs);
    }

    [Fact]
    public void Main_window_dialogs_and_model_work_end_to_end() => RunSta(() =>
    {
        Ui.TestMode = true;
        var app = new App();
        app.InitializeComponent(); // resursi iz App.xaml (StartupUri se ne koristi jer Run() ne zovemo)

        var folder = Path.Combine(Path.GetTempPath(), "fm-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var project = Path.Combine(folder, "Test projekat.fmdb");
        AppSettings.LastProject = null;

        var w = new MainWindow { Width = 1400, Height = 860, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        w.Show();
        Pump();
        Screenshot((FrameworkElement)w.Content, "00-pocetni-ekran");

        var vm = (MainViewModel)w.DataContext;
        vm.OpenProject(project);
        var today = DateTime.Today;
        vm.SaveOrder(new WorkOrder { Title = "Curi voda u toaletu", Priority = Priority.Urgent, Location = "Prizemlje", DueDate = today.AddDays(-2), Assignee = "Marko" });
        vm.SaveOrder(new WorkOrder { Title = "Zamena sijalica u hodniku", Priority = Priority.Low, Location = "Sprat 1", DueDate = today.AddDays(5) });
        vm.SaveOrder(new WorkOrder { Title = "Servis lifta", Type = WorkOrderType.Preventive, Status = WorkOrderStatus.Done, Cost = 18500m });
        vm.SavePlan(new MaintenancePlan { Name = "Zamena filtera klima komore", Equipment = "K1", IntervalDays = 90, LastDone = today.AddDays(-95) });
        vm.SavePlan(new MaintenancePlan { Name = "Pregled PP aparata", IntervalDays = 180, LastDone = today.AddDays(-176) });
        Pump();
        Assert.Equal(2, vm.Stats.OpenOrders);
        Assert.Equal(1, vm.Stats.OverdueOrders);
        Screenshot((FrameworkElement)w.Content, "01-pregled");

        w.Tabs.SelectedIndex = 1; Pump();
        Assert.Equal(2, vm.Orders.Count);
        Screenshot((FrameworkElement)w.Content, "02-nalozi");

        w.Tabs.SelectedIndex = 2; Pump();
        Screenshot((FrameworkElement)w.Content, "03-preventiva");

        // Dijalozi
        var od = new WorkOrderDialog(vm.AllOrders[0], vm) { ShowActivated = false };
        od.Show(); Pump();
        Screenshot((FrameworkElement)od.Content, "04-dijalog-nalog");
        od.Close();
        var pd = new PlanDialog(new MaintenancePlan { Name = "Test" }, vm) { ShowActivated = false };
        pd.Show(); Pump(); pd.Close();

        // 3D model
        var sample = SamplePath();
        if (sample is not null)
        {
            vm.ImportModel(sample);
            Assert.True(File.Exists(Path.Combine(folder, "Modeli", "AC20-FZK-Haus.ifc")));
            w.Tabs.SelectedItem = w.ModelTab;
            PumpUntil(() => w.ModelView.IsModelLoaded, TimeSpan.FromMinutes(2));
            Pump(500);
            Assert.True(w.ModelView.MeshCount > 50, $"Premalo 3D delova: {w.ModelView.MeshCount}");
            Screenshot((FrameworkElement)w.Content, "05-model");

            // Nalog vezan za zid → zid se boji, a izbor prikazuje svojstva
            var model = w.ModelView.LoadedModel!;
            var wall = model.Tree[0].Categories.First(c => c.Name == "Zidovi").Elements[0];
            vm.SaveOrder(new WorkOrder { Title = "Pukotina na zidu", Priority = Priority.Urgent, ElementGuid = wall.GlobalId, ElementName = wall.LongName });
            var roof = model.Elements.Values.First(e => e.IfcType == "IFCSLAB" && e.Storey == "Dachgeschoss");
            w.ModelView.SelectByGuid(roof.GlobalId);
            Pump(800);
            Assert.Equal(Visibility.Visible, w.ModelView.SelectionPanel.Visibility);
            Assert.NotNull(w.ModelView.PropertyGroups.ItemsSource);
            w.ModelView.Viewport.ZoomExtents(0);
            Pump(500);
            Screenshot((FrameworkElement)w.Content, "06-model-izbor");
        }

        w.Close();
        vm.CloseProject();
        AppSettings.LastProject = null;
    });
}
