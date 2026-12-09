using System.Windows;
using System.Windows.Input;
using Fm.App.ViewModels;
using Fm.Core;

namespace Fm.App.Views;

public sealed class PlanEditor
{
    public required MaintenancePlan Plan { get; init; }
    public required IReadOnlyList<string> KnownLocations { get; init; }
    public required IReadOnlyList<string> KnownEquipment { get; init; }
    public string IntervalText { get; set; } = "";
}

public partial class PlanDialog : Window
{
    private readonly PlanEditor _editor;
    public bool Deleted { get; private set; }
    public MaintenancePlan Result => _editor.Plan;

    public PlanDialog(MaintenancePlan plan, MainViewModel vm)
    {
        InitializeComponent();
        _editor = new PlanEditor
        {
            Plan = plan.Clone(),
            KnownLocations = vm.KnownLocations,
            KnownEquipment = vm.KnownEquipment,
            IntervalText = plan.IntervalDays.ToString(),
        };
        DataContext = _editor;
        var isNew = plan.Id == 0;
        HeaderText.Text = isNew ? "Novi preventivni plan" : "Izmena preventivnog plana";
        DeleteButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        ElementText.Text = string.IsNullOrEmpty(plan.ElementGuid) ? "" : $"🧊 Element modela: {plan.ElementName}";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Keyboard.FocusedElement is FrameworkElement fe)
            fe.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));

        if (string.IsNullOrWhiteSpace(_editor.Plan.Name))
        {
            MessageBox.Show(this, "Unesi naziv aktivnosti.", "Plan", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(_editor.IntervalText.Trim(), out var days) || days < 1)
        {
            MessageBox.Show(this, "Interval mora biti ceo broj dana (najmanje 1).", "Plan", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _editor.Plan.IntervalDays = days;
        DialogResult = true;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Obrisati plan \"{_editor.Plan.Name}\"?", "Brisanje", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Deleted = true;
        DialogResult = true;
    }
}
