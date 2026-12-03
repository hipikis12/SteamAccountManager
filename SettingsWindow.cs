using System.IO;
using System.Windows;
using System.Windows.Controls;
using SteamAccountManager.Services;

namespace SteamAccountManager;

public sealed class SettingsWindow : Window
{
    public LocalPreferences Result { get; private set; }
    public SettingsWindow(LocalPreferences current, bool browserReady, string folder)
    {
        Result = current;
        Title = "Configurações e diagnóstico"; Width = 600; Height = 490;
        MinWidth = 440; MinHeight = 380; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Bloqueio automático do cofre", FontSize = 20, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = "Minutos de inatividade (fora de janelas modais):", Margin = new Thickness(0, 10, 0, 5) });
        var minutes = new ComboBox { ItemsSource = LocalPreferences.AllowedMinutes, SelectedItem = current.IdleMinutes, Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(minutes);
        panel.Children.Add(new TextBlock { Text = "Backup automático local (horas; 0 = desativado):", Margin = new Thickness(0, 12, 0, 5), TextWrapping = TextWrapping.Wrap });
        var backupHours = new ComboBox { ItemsSource = LocalPreferences.AllowedBackupHours, SelectedItem = current.BackupHours, Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(backupHours);
        panel.Children.Add(new TextBlock { Text = "Somente com o aplicativo aberto e o cofre desbloqueado. Não remove cópias antigas.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = "Diagnóstico local (sem instalar ou executar dependências)", FontSize = 16, Margin = new Thickness(0, 22, 0, 8), TextWrapping = TextWrapping.Wrap });
        var node = AtomicMailReader.DefaultNode;
        var npx = Path.Combine(Path.GetDirectoryName(node)!, "node_modules", "npm", "bin", "npx-cli.js");
        foreach (var item in new[] { $"Runtime .NET em execução: {Environment.Version}", $"WebView2: {(browserReady ? "inicializado" : "não inicializado")}", $"Node.js no caminho padrão: {(File.Exists(node) ? "encontrado" : "não encontrado")}", $"npx no caminho padrão: {(File.Exists(npx) ? "encontrado" : "não encontrado")}", "Atomic Mail CLI e acesso JMAP: não verificados." })
            panel.Children.Add(new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        panel.Children.Add(new TextBlock { Text = "O log local guarda apenas horários e tipos de eventos. Não inclui dados de contas. Não é incluído no backup.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 4) });
        var show = new Button { Content = "Ver log local", Padding = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left };
        show.Click += (_, _) => {
            try {
                var path = Path.Combine(folder, "activity.log");
                var body = File.Exists(path) && new FileInfo(path).Length <= 256 * 1024 ? File.ReadAllText(path) : "Log ausente ou acima do limite de visualização.";
                new Window { Owner = this, Title = "Eventos locais", Width = 640, Height = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new TextBox { Text = body, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12) } }.ShowDialog();
            } catch (Exception) { MessageBox.Show(this, "Não foi possível abrir o log."); }
        };
        panel.Children.Add(show);
        var save = new Button { Content = "Salvar configurações", Padding = new Thickness(10), Margin = new Thickness(0, 16, 0, 0), IsDefault = true };
        save.Click += (_, _) => { if (minutes.SelectedItem is int value && backupHours.SelectedItem is int hours) { Result = new(value, hours); DialogResult = true; } };
        panel.Children.Add(save);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
