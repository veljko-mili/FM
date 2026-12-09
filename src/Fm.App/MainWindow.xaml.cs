using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Fm.App.ViewModels;
using Fm.App.Views;
using Fm.Core;
using Microsoft.Win32;

namespace Fm.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        ModelView.Attach(_vm);
        ModelView.OpenOrderRequested += o => EditOrder(o);
        ModelView.NewOrderRequested += o => EditOrder(o);
        ModelView.NewPlanRequested += p => EditPlan(p);
        Loaded += (_, _) => ReopenLastProject();
        Closed += (_, _) => _vm.CloseProject();
    }

    private void ReopenLastProject()
    {
        var last = AppSettings.LastProject;
        if (string.IsNullOrEmpty(last) || !File.Exists(last)) return;
        try { _vm.OpenProject(last); }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Poslednji projekat nije mogao da se otvori:\n{ex.Message}", "Projekat", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------- Fajl meni ----------
    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Novi projekat",
            Filter = $"FM projekat (*{ProjectDatabase.FileExtension})|*{ProjectDatabase.FileExtension}",
            FileName = "Novi projekat" + ProjectDatabase.FileExtension,
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
        OpenProject(dlg.FileName);
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Otvori projekat",
            Filter = $"FM projekat (*{ProjectDatabase.FileExtension})|*{ProjectDatabase.FileExtension}",
        };
        if (dlg.ShowDialog(this) == true) OpenProject(dlg.FileName);
    }

    private void OpenProject(string path)
    {
        try
        {
            _vm.OpenProject(path);
            Tabs.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Projekat nije mogao da se otvori:\n{ex.Message}", "Projekat", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void CloseProject_Click(object sender, RoutedEventArgs e)
    {
        _vm.CloseProject();
        AppSettings.LastProject = null;
        await ModelView.EnsureLoadedAsync();
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Izvoz naloga",
            Filter = "CSV za Excel (*.csv)|*.csv",
            FileName = $"Nalozi {DateTime.Today:yyyy-MM-dd}.csv",
        };
        if (dlg.ShowDialog(this) != true) return;
        _vm.ExportOrdersCsv(dlg.FileName);
        MessageBox.Show(this, "Nalozi su izvezeni.", "Izvoz", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Db is { } db) Process.Start(new ProcessStartInfo("explorer.exe", db.ProjectFolder) { UseShellExecute = true });
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private async void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged iz tabela "propada" do TabControl-a – reagujemo samo na promenu taba
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
        if (Tabs.SelectedItem == ModelTab) await ModelView.EnsureLoadedAsync();
    }

    // ---------- Nalozi ----------
    private WorkOrderRow? SelectedOrderRow => OrdersGrid.SelectedItem as WorkOrderRow;

    private void NewOrder_Click(object sender, RoutedEventArgs e) => EditOrder(new WorkOrder());

    private void EditOrder_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedOrderRow is { } r) EditOrder(r.Order);
    }

    private void OrderGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: WorkOrderRow r } && IsOnRow(e)) EditOrder(r.Order);
    }

    private void OrderInModel_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedOrderRow?.Order is { ElementGuid: { Length: > 0 } guid }) ShowInModel(guid);
        else MessageBox.Show(this, "Izabrani nalog nije vezan za element modela.", "Model", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void EditOrder(WorkOrder order)
    {
        if (_vm.Db is null) return;
        var dlg = new WorkOrderDialog(order, _vm) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        try
        {
            switch (dlg.Outcome)
            {
                case WorkOrderDialogResult.Saved:
                    _vm.SaveOrder(dlg.Result);
                    break;
                case WorkOrderDialogResult.Deleted:
                    _vm.DeleteOrder(order);
                    break;
                case WorkOrderDialogResult.ShowInModel when dlg.Result.ElementGuid is { } guid:
                    ShowInModel(guid);
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Nalog", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ShowInModel(string guid)
    {
        Tabs.SelectedItem = ModelTab;
        await ModelView.EnsureLoadedAsync();
        ModelView.SelectByGuid(guid);
    }

    // ---------- Preventiva ----------
    private PlanRow? SelectedPlanRow => PlansGrid.SelectedItem as PlanRow;

    private void NewPlan_Click(object sender, RoutedEventArgs e) => EditPlan(new MaintenancePlan());

    private void EditPlan_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPlanRow is { } r) EditPlan(r.Plan);
    }

    private void PlanGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: PlanRow r } && IsOnRow(e)) EditPlan(r.Plan);
    }

    private void EditPlan(MaintenancePlan plan)
    {
        if (_vm.Db is null) return;
        var dlg = new PlanDialog(plan, _vm) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        try
        {
            if (dlg.Deleted) _vm.DeletePlan(plan);
            else _vm.SavePlan(dlg.Result);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Plan", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PlanDone_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPlanRow is not { } r) return;
        if (MessageBox.Show(this, $"Označiti \"{r.Name}\" kao izvršeno danas?", "Preventiva", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _vm.MarkPlanDone(r.Plan);
    }

    private void PlanToOrder_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPlanRow is { } r) EditOrder(MainViewModel.OrderFromPlan(r.Plan));
    }

    /// <summary>Dupli klik na zaglavlje kolone ne treba da otvara red.</summary>
    private static bool IsOnRow(MouseButtonEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not DataGridRow and not DataGridColumnHeader)
            d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        return d is DataGridRow;
    }
}
