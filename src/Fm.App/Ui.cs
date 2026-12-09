using System.Windows;

namespace Fm.App;

/// <summary>Poruke korisniku. U automatskim testovima se ne prikazuju (da test ne bi stao), već bacaju izuzetak.</summary>
internal static class Ui
{
    internal static bool TestMode { get; set; }

    public static MessageBoxResult Show(Window? owner, string text, string caption, MessageBoxButton buttons, MessageBoxImage icon)
    {
        if (TestMode)
        {
            if (icon == MessageBoxImage.Question) return MessageBoxResult.Yes;
            if (icon == MessageBoxImage.Information) return MessageBoxResult.OK;
            throw new InvalidOperationException($"[{caption}] {text}");
        }
        return owner is null
            ? MessageBox.Show(text, caption, buttons, icon)
            : MessageBox.Show(owner, text, caption, buttons, icon);
    }

    public static MessageBoxResult Show(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon) =>
        Show(null, text, caption, buttons, icon);
}
