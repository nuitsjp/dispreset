using System;
using System.Windows;

namespace DisPreset.View;

public partial class NameDialog : Window
{
    private readonly Action<string> _save;

    internal NameDialog(string? previous, Action<string> save)
    {
        InitializeComponent();
        _save = save;
        Title = previous == null ? "現在の構成を保存" : "名前を変更";
        Input.MaxLength = PresetStore.NameLimit;
        Input.Text = previous ?? "";
        Input.SelectAll();
        Loaded += (_, _) => Input.Focus();
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _save(Input.Text);
            DialogResult = true;
        }
        catch (Exception error) when (MainWindow.IsUserError(error))
        {
            ErrorText.Text = error.Message;
            Input.Focus();
        }
    }
}
