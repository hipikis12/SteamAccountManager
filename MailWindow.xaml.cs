using System.IO;
using System.Windows;
using Microsoft.Win32;
using SteamAccountManager.Services;

namespace SteamAccountManager;

public partial class MailWindow : Window
{
    private CancellationTokenSource? active;
    private bool closed;
    private MailRegistration? registered;
    public MailRegistration? SavedRegistration { get; private set; }
    public string? SavedFolder { get; private set; }
    public MailWindow(string associatedEmail, string linkedFolder)
    {
        InitializeComponent();
        Context.Text = string.IsNullOrWhiteSpace(associatedEmail) ? "Nenhum e-mail associado ao registro selecionado." : "E-mail informado no registro: " + associatedEmail + " (identidade da caixa não verificada).";
        NodePath.Text = AtomicMailReader.DefaultNode;
        var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".atomicmail");
        if (!string.IsNullOrWhiteSpace(linkedFolder)) Folder.Text = linkedFolder;
        else if (File.Exists(Path.Combine(defaultFolder, "credentials.json"))) Folder.Text = defaultFolder;
        Closed += (_, _) => { closed = true; active?.Cancel(); Messages.ItemsSource = null; Folder.Clear(); NodePath.Clear(); };
    }
    private void SelectFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Selecionar caixa Atomic Mail existente" };
        if (dialog.ShowDialog(this) == true) { Folder.Text = dialog.FolderName; registered = null; RegisterMail.IsEnabled = true; Messages.ItemsSource = null; }
    }
    private void SelectNode(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Node.js|node.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) NodePath.Text = dialog.FileName;
    }
    private async void Load(object sender, RoutedEventArgs e)
    {
        if (active is not null) return;
        using var operation = new CancellationTokenSource(); active = operation;
        LoadMail.IsEnabled = ChooseFolder.IsEnabled = ChooseNode.IsEnabled = SaveLink.IsEnabled = RegisterMail.IsEnabled = false;
        CancelMail.IsEnabled = true; Messages.ItemsSource = null; MessageStatus.Text = "Consultando caixa de entrada...";
        try {
            var items = await AtomicMailReader.ReadAsync(NodePath.Text, Folder.Text, operation.Token);
            if (!closed) { Messages.ItemsSource = items; MessageStatus.Text = $"{items.Count} mensagens encontradas. Dados exibidos apenas durante esta consulta."; }
        } catch (OperationCanceledException) { if (!closed) MessageStatus.Text = "Consulta cancelada."; }
        catch (TimeoutException) { if (!closed) MessageStatus.Text = "A consulta excedeu o limite permitido."; }
        catch (InvalidOperationException ex) { if (!closed) MessageStatus.Text = ex.Message; }
        catch (Exception) { if (!closed) MessageStatus.Text = "Não foi possível ler a resposta. Confira o cliente e a conexão."; }
        finally { active = null; if (!closed) { LoadMail.IsEnabled = ChooseFolder.IsEnabled = ChooseNode.IsEnabled = SaveLink.IsEnabled = true; RegisterMail.IsEnabled = registered is null; CancelMail.IsEnabled = false; } }
    }
    private async void Register(object sender, RoutedEventArgs e)
    {
        if (active is not null || registered is not null) return;
        var username = Username.Text.Trim();
        if (!MailRegistration.IsUsername(username)) { MessageStatus.Text = "Escolha um nome de 5 a 21 letras, numeros ou _."; return; }
        var watch = WatchMode.SelectedIndex == 0 ? "scheduled" : "on-demand";
        var picker = new OpenFolderDialog { Title = "Escolha uma pasta nova e vazia, fora do repositorio Git" };
        if (picker.ShowDialog(this) != true) return;
        var path = picker.FolderName;
        for (var parent = new DirectoryInfo(path); parent is not null; parent = parent.Parent) {
            if (Directory.Exists(Path.Combine(parent.FullName, ".git")) || File.Exists(Path.Combine(parent.FullName, ".git"))) { MessageStatus.Text = "Escolha uma pasta fora de qualquer repositorio Git."; return; }
        }
        if (MessageBox.Show(this, $"Registrar somente {username}@atomicmail.ai nesta pasta? O CLI guarda as credenciais localmente. Nunca compartilhe a pasta. O modo scheduled nao configura agendamento neste aplicativo.", "Confirmar registro individual", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        using var operation = new CancellationTokenSource(); active = operation;
        LoadMail.IsEnabled = ChooseFolder.IsEnabled = ChooseNode.IsEnabled = SaveLink.IsEnabled = RegisterMail.IsEnabled = false;
        CancelMail.IsEnabled = true; Messages.ItemsSource = null; Folder.Text = path; registered = null;
        MessageStatus.Text = "Registrando caixa. Nao feche a janela durante a operacao.";
        try {
            registered = await AtomicMailReader.RegisterAsync(NodePath.Text, path, username, watch, operation.Token);
            if (!closed) MessageStatus.Text = "Caixa registrada. Clique em Salvar vinculo e fechar para gravar o endereco e identificador no cofre. A consulta permanece manual.";
        } catch (Exception) { if (!closed) MessageStatus.Text = "Registro nao confirmado. Preserve a pasta; confira o CLI manualmente antes de tentar outro registro."; }
        finally { active = null; if (!closed) { LoadMail.IsEnabled = ChooseFolder.IsEnabled = ChooseNode.IsEnabled = SaveLink.IsEnabled = true; RegisterMail.IsEnabled = registered is null; CancelMail.IsEnabled = false; } }
    }
    private void SaveAssociation(object sender, RoutedEventArgs e)
    {
        if (active is not null) return;
        try {
            if (!Path.IsPathFullyQualified(Folder.Text) || !File.Exists(Path.Combine(Folder.Text, "credentials.json"))) { MessageStatus.Text = "Selecione uma pasta de credenciais existente."; return; }
            if (MessageBox.Show(this, registered is null ? "Salvar apenas a referência desta pasta no cofre? Não confirma a identidade da caixa e não copia as credenciais." : $"Salvar o endereço {registered.Inbox}, identificador e referência da pasta no cofre, substituindo o e-mail anterior do registro? As credenciais ficam na pasta original.", "Vincular caixa própria", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            SavedFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder.Text)); SavedRegistration = registered; DialogResult = true;
        } catch (Exception) { MessageStatus.Text = "Pasta inválida."; }
    }
    private void Cancel(object sender, RoutedEventArgs e) => active?.Cancel();
}
