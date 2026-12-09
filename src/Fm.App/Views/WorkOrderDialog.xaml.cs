using System.Globalization;
using System.Windows;
using Fm.App.ViewModels;
using Fm.Core;

namespace Fm.App.Views;

public sealed class WorkOrderEditor
{
    public required WorkOrder Order { get; init; }
    public required IReadOnlyList<string> KnownLocations { get; init; }
    public required IReadOnlyList<string> KnownEquipment { get; init; }
    public required IReadOnlyList<string> KnownAssignees { get; init; }
    public string CostText { get; set; } = "";

    public IReadOnlyList<Option<WorkOrderType>> Types { get; } = Enum.GetValues<WorkOrderType>().Select(v => new Option<WorkOrderType>(v, Labels.Of(v))).ToList();
    public IReadOnlyList<Option<Priority>> Priorities { get; } = Enum.GetValues<Priority>().Select(v => new Option<Priority>(v, Labels.Of(v))).ToList();
    public IReadOnlyList<Option<WorkOrderStatus>> Statuses { get; } = Enum.GetValues<WorkOrderStatus>().Select(v => new Option<WorkOrderStatus>(v, Labels.Of(v))).ToList();
}

public enum WorkOrderDialogResult { Cancelled, Saved, Deleted, ShowInModel }

public partial class WorkOrderDialog : Window
{
    private readonly WorkOrderEditor _editor;

    public WorkOrderDialogResult Outcome { get; private set; } = WorkOrderDialogResult.Cancelled;
    /// <summary>Izmenjena kopija naloga (original se ne menja dok se ne sačuva).</summary>
    public WorkOrder Result => _editor.Order;

    public WorkOrderDialog(WorkOrder order, MainViewModel vm)
    {
        InitializeComponent();
        _editor = new WorkOrderEditor
        {
            Order = order.Clone(),
            KnownLocations = vm.KnownLocations,
            KnownEquipment = vm.KnownEquipment,
            KnownAssignees = vm.KnownAssignees,
            CostText = order.Cost?.ToString("0.##", CultureInfo.CurrentCulture) ?? "",
        };
        DataContext = _editor;

        var isNew = order.Id == 0;
        HeaderText.Text = isNew ? "Novi nalog" : $"Nalog #{order.Number}";
        DeleteButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        MetaText.Text = isNew ? "" : $"Kreirano {order.CreatedAt:dd.MM.yyyy.}" + (order.CompletedAt is { } c ? $" · Završeno {c:dd.MM.yyyy.}" : "");
        UpdateElementBox();
    }

    private void UpdateElementBox() =>
        ElementBox.Visibility = string.IsNullOrEmpty(_editor.Order.ElementGuid) ? Visibility.Collapsed : Visibility.Visible;

    private bool Validate()
    {
        if (string.IsNullOrWhiteSpace(_editor.Order.Title))
        {
            MessageBox.Show(this, "Unesi naslov naloga.", "Nalog", MessageBoxButton.OK, MessageBoxImage.Warning);
            TitleBox.Focus();
            return false;
        }
        var cost = _editor.CostText.Trim();
        if (cost.Length == 0) _editor.Order.Cost = null;
        else if (decimal.TryParse(cost, NumberStyles.Number, CultureInfo.CurrentCulture, out var c) && c >= 0) _editor.Order.Cost = c;
        else
        {
            MessageBox.Show(this, "Trošak mora biti broj (npr. 1500 ili 1.500,50).", "Nalog", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Editable ComboBox upisuje vrednost tek na gubitak fokusa
        Keyboard_Commit();
        if (!Validate()) return;
        Outcome = WorkOrderDialogResult.Saved;
        DialogResult = true;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Obrisati nalog #{_editor.Order.Number}?", "Brisanje", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Outcome = WorkOrderDialogResult.Deleted;
        DialogResult = true;
    }

    private void ShowInModel_Click(object sender, RoutedEventArgs e)
    {
        Outcome = WorkOrderDialogResult.ShowInModel;
        DialogResult = true;
    }

    private void Unlink_Click(object sender, RoutedEventArgs e)
    {
        _editor.Order.ElementGuid = null;
        _editor.Order.ElementName = null;
        UpdateElementBox();
    }

    private void Keyboard_Commit()
    {
        if (System.Windows.Input.Keyboard.FocusedElement is FrameworkElement fe)
        {
            fe.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next));
        }
    }
}
