using System.Windows;
using System.Windows.Controls;

namespace SteamAccountManager;

internal sealed class PasswordWindow : Window
{
    private readonly PasswordBox first = new() { MaxLength = 1024, Margin = new Thickness(0,8,0,8) };
    private readonly PasswordBox second = new() { MaxLength = 1024, Margin = new Thickness(0,8,0,8) };
    public string TakePassword() { var value = first.Password; first.Clear(); second.Clear(); return value; }
    public PasswordWindow(Window owner, string title, bool create)
    {
        Owner = owner; Title = title; Width = 450; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = create ? "Crie uma senha mestra (mínimo de 12 caracteres). Sem ela não será possível recuperar o cofre." : "Digite a senha do cofre.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(first);
        if (create) { panel.Children.Add(new TextBlock { Text = "Confirme a senha" }); panel.Children.Add(second); }
        var ok = new Button { Content = "Continuar", IsDefault = true, Padding = new Thickness(8), Margin = new Thickness(0,8,0,4) };
        ok.Click += (_, _) => {
            if (create && (first.Password.Length < 12 || first.Password != second.Password)) { MessageBox.Show(this, "As senhas devem coincidir e ter pelo menos 12 caracteres."); return; }
            DialogResult = true;
        };
        panel.Children.Add(ok);
        panel.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(8) });
        Content = panel; Loaded += (_, _) => first.Focus();
    }
}
