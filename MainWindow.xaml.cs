using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using SteamAccountManager.Models;
using SteamAccountManager.Services;

namespace SteamAccountManager;
public partial class MainWindow : Window
{
    private readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamAccountManager");
    private string LegacyFile => Path.Combine(folder, "accounts.vault");
    private string DataFile => Path.Combine(folder, "accounts.db");
    private string BackupFolder => Path.Combine(folder, "backups");
    private SqliteVaultStore Store => new(DataFile);
    private readonly DispatcherTimer idleTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private long lastActivity;
    private long nextBackupCheck;
    private DateTimeOffset? lastAutomaticBackup;
    private int modalDepth;
    private bool locking;
    private sealed record GroupChoice(string Label, string? Value);
    private List<AccountRecord> records = new();
    private Vault? vault;
    private FileStream? instanceLock;
    private Guid? editing;
    private bool refreshing;
    private LocalPreferences preferences = new();
    private ActivityJournal Journal => new(folder);

    public MainWindow()
    {
        InitializeComponent();
        Guard.ItemsSource = AccountRecord.Statuses;
        Guard.SelectedIndex = 0;
        GuardFilter.ItemsSource = new[] { "Todos" }.Concat(AccountRecord.Statuses).ToArray();
        GuardFilter.SelectedIndex = 0;
        GroupFilter.DisplayMemberPath = nameof(GroupChoice.Label);
        InputManager.Current.PreProcessInput += TrackInput;
        idleTimer.Tick += CheckIdle;
        Loaded += async (_, _) => {
            try {
                Directory.CreateDirectory(folder);
                instanceLock = new FileStream(Path.Combine(folder, "instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                preferences = LocalPreferences.Load(folder); UpdateIdleLabel();
                LoadBackupSchedule();
                if (!Unlock()) { Close(); return; }
                Journal.Write("vault_opened");
                idleTimer.Start();
            } catch (Exception ex) { MessageBox.Show(this, "Não foi possível abrir o cofre: " + ex.Message); Close(); return; }
            try {
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "WebView2"));
                await Browser.EnsureCoreWebView2Async(env);
                Browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
                Browser.CoreWebView2.Settings.AreHostObjectsAllowed = false;
                Browser.CoreWebView2.Settings.IsWebMessageEnabled = false;
                Browser.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                Browser.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                Browser.CoreWebView2.NavigationStarting += (_, e) => {
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "help.steampowered.com") e.Cancel = true;
                };
                Browser.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
                Browser.CoreWebView2.Navigate("https://help.steampowered.com/pt-br/");
            } catch (Exception ex) { Status.Text = "Cofre disponível. WebView2 indisponível: " + ex.Message; }
        };
        Closed += (_, _) => { idleTimer.Stop(); InputManager.Current.PreProcessInput -= TrackInput; vault?.Dispose(); records.Clear(); Browser.Dispose(); instanceLock?.Dispose(); };
    }
    private string? Prompt(string title, bool create = false)
    {
        var dialog = new PasswordWindow(this, title, create);
        return dialog.ShowDialog() == true ? dialog.TakePassword() : null;
    }
    private bool Unlock()
    {
        bool migrate = !Store.Exists && File.Exists(LegacyFile);
        bool create = !Store.Exists && !migrate;
        while (true) {
            var password = Prompt(create ? "Criar cofre" : "Desbloquear cofre", create);
            if (password is null) return false;
            try {
                if (create) {
                    using var candidate = Vault.Create(password);
                    Store.Initialize(candidate, new List<AccountRecord>());
                } else if (migrate) {
                    var (legacy, previous) = Vault.Open(LegacyFile, password);
                    using (legacy) Store.Initialize(legacy, previous);
                }
                (vault, records) = Store.Open(password);
                Root.IsEnabled = true; ClearEditor(); Refresh();
                lastActivity = Environment.TickCount64;
                Status.Text = migrate ? "Migração concluída. O cofre antigo foi preservado." : "Cofre desbloqueado. Não inclua senhas, tokens ou códigos nos registros.";
                return true;
            } catch (CryptographicException) { MessageBox.Show(this, "Senha incorreta ou cofre adulterado."); }
            catch (Exception ex) { MessageBox.Show(this, "Não foi possível abrir o cofre: " + ex.Message); return false; }
        }
    }
    private void Refresh()
    {
        if (refreshing || Accounts is null || Search is null || Count is null || GroupFilter is null || GuardFilter is null || Dashboard is null) return;
        var query = Search.Text.Trim();
        refreshing = true;
        try {
            var previousGroup = (GroupFilter.SelectedItem as GroupChoice)?.Value;
            var groups = new[] { new GroupChoice("Todos", null), new GroupChoice("Sem grupo", "") }
                .Concat(records.Select(r => r.Group).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g, StringComparer.OrdinalIgnoreCase).Select(g => new GroupChoice("Grupo: " + g, g))).ToArray();
            GroupFilter.ItemsSource = groups;
            var selectedGroup = groups.FirstOrDefault(g => string.Equals(g.Value, previousGroup, StringComparison.OrdinalIgnoreCase)) ?? groups[0];
            GroupFilter.SelectedItem = selectedGroup;
            var status = GuardFilter.SelectedIndex <= 0 ? null : GuardFilter.SelectedItem as string;
            var shown = records.Where(r => (r.Alias.Contains(query, StringComparison.OrdinalIgnoreCase) || r.Email.Contains(query, StringComparison.OrdinalIgnoreCase) || r.Group.Contains(query, StringComparison.OrdinalIgnoreCase))
                && (selectedGroup.Value is null || string.Equals(r.Group, selectedGroup.Value, StringComparison.OrdinalIgnoreCase))
                && (status is null || r.GuardStatus == status)).OrderBy(r => r.Alias, StringComparer.OrdinalIgnoreCase).ToArray();
            Accounts.ItemsSource = shown;
            Accounts.SelectedItem = shown.FirstOrDefault(r => r.Id == editing);
            if (editing.HasValue && Accounts.SelectedItem is null) ClearEditor();
            Count.Text = $"Exibindo {shown.Length} de {records.Count} registros";
            Dashboard.Text = $"Grupos: {groups.Length - 2}  |  Guard móvel: {records.Count(r => r.GuardStatus == AccountRecord.Statuses[2])}  |  Pendentes: {records.Count(r => r.GuardStatus == AccountRecord.Statuses[3])} (manual)";
        } finally { refreshing = false; }
    }
    private void SearchChanged(object sender, TextChangedEventArgs e) => Refresh();
    private void FilterChanged(object sender, SelectionChangedEventArgs e) => Refresh();
    private void Selected(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || Accounts.SelectedItem is not AccountRecord r) return;
        editing = r.Id; Alias.Text = r.Alias; Email.Text = r.Email; Guard.SelectedItem = r.GuardStatus; Notes.Text = r.Notes; GroupName.Text = r.Group; UpdateMailboxLabel(r);
    }
    private void ClearEditor() { editing = null; Accounts.SelectedItem = null; Alias.Clear(); Email.Clear(); Guard.SelectedIndex = 0; Notes.Clear(); GroupName.Clear(); UpdateMailboxLabel(null); }
    private void NewRecord(object sender, RoutedEventArgs e) => ClearEditor();
    private void Persist(List<AccountRecord> next)
    {
        Store.Save(vault ?? throw new InvalidOperationException("Cofre bloqueado."), next);
        records = next; Refresh();
    }
    private void SaveRecord(object sender, RoutedEventArgs e)
    {
        try {
            var row = new AccountRecord(editing ?? Guid.NewGuid(), Alias.Text.Trim(), Email.Text.Trim(), Guard.SelectedItem as string ?? AccountRecord.Statuses[0], Notes.Text.Trim(), GroupName.Text.Trim(), records.FirstOrDefault(r => r.Id == editing)?.MailboxFolder ?? "", records.FirstOrDefault(r => r.Id == editing)?.MailboxAccountId ?? "");
            var next = records.Where(r => r.Id != row.Id).Append(row).ToList();
            Persist(next); editing = row.Id; Refresh(); UpdateMailboxLabel(records.FirstOrDefault(r => r.Id == editing)); Status.Text = "Registro salvo no cofre."; Journal.Write("record_saved");
        } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void RemoveRecord(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        if (editing is not Guid id || MessageBox.Show(this, "Remover o registro local?", "Confirmação", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { Persist(records.Where(r => r.Id != id).ToList()); ClearEditor(); Status.Text = "Registro removido."; Journal.Write("record_removed"); } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void Backup(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        var dialog = new SaveFileDialog { Filter = "Backup criptografado|*.sbackup", FileName = $"SteamManager_{DateTime.Now:yyyy-MM-dd_HHmm}.sbackup", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { if (!string.Equals(Path.GetExtension(dialog.FileName), ".sbackup", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use a extensão .sbackup."); (vault ?? throw new InvalidOperationException()).Save(dialog.FileName, records); Status.Text = "Backup criptografado salvo. Guarde a senha mestra separadamente."; } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void Restore(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        var dialog = new OpenFileDialog { Filter = "Backup criptografado|*.sbackup" };
        if (dialog.ShowDialog(this) != true) return;
        var password = Prompt("Senha do backup"); if (password is null) return;
        try {
            var (source, imported) = Vault.Open(dialog.FileName, password);
            using (source) {
                if (MessageBox.Show(this, $"Substituir os {records.Count} registros atuais pelos {imported.Count} do backup? Uma cópia local dos registros atuais será criada antes da substituição.", "Restaurar cofre", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                SaveLocalBackup(); Persist(imported); ClearEditor(); Status.Text = "Backup restaurado. Uma cópia dos registros anteriores foi guardada no histórico local.";
            }
        } catch (CryptographicException) { Status.Text = "Senha incorreta ou backup adulterado."; }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void ImportLegacy(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        var dialog = new OpenFileDialog { Filter = "Lista JSON v0.1|*.json", InitialDirectory = folder };
        if (dialog.ShowDialog(this) != true) return;
        try {
            if (new FileInfo(dialog.FileName).Length > 1024 * 1024) throw new InvalidDataException("Arquivo muito grande.");
            var old = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(dialog.FileName)) ?? throw new InvalidDataException("Lista inválida.");
            var next = records.ToList(); var aliases = new HashSet<string>(records.Select(r => r.Alias), StringComparer.OrdinalIgnoreCase);
            foreach (var name in old) { var n = name?.Trim(); if (!string.IsNullOrWhiteSpace(n) && n.Length <= 100 && aliases.Add(n)) next.Add(new AccountRecord(Guid.NewGuid(), n, "", AccountRecord.Statuses[0], "")); }
            int added = next.Count - records.Count;
            Persist(next); ClearEditor(); Status.Text = $"{added} registros importados. O JSON original não foi apagado; proteja-o ou remova-o manualmente.";
        } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void SaveLocalBackup(bool automatic = false)
    {
        Directory.CreateDirectory(BackupFolder);
        var filename = $"backup-{(automatic ? "auto-" : "")}{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.sbackup";
        (vault ?? throw new InvalidOperationException("Cofre bloqueado.")).Save(Path.Combine(BackupFolder, filename), records);
    }
    private void LocalBackup(object sender, RoutedEventArgs e)
    {
        try { SaveLocalBackup(); Status.Text = "Backup local criado no histórico."; Journal.Write("backup_created"); }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void ShowHistory(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        try {
            Directory.CreateDirectory(BackupFolder);
            var entries = new DirectoryInfo(BackupFolder).EnumerateFiles("backup-*.sbackup")
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(30)
                .Select(f => $"{f.LastWriteTime:g} — {f.Length:N0} bytes — {f.Name}").ToArray();
            if (entries.Length == 0) { MessageBox.Show(this, "Nenhum backup local."); return; }
            var dialog = new Window { Owner = this, Title = "Histórico (até 30 recentes)", Width = 760, Height = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new DockPanel { Margin = new Thickness(12) };
            var open = new Button { Content = "Abrir pasta de backups", Padding = new Thickness(10), Margin = new Thickness(0, 8, 0, 0) };
            open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(BackupFolder) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(dialog, ex.Message); } };
            DockPanel.SetDock(open, Dock.Bottom); panel.Children.Add(open);
            panel.Children.Add(new ListBox { ItemsSource = entries }); dialog.Content = panel; dialog.ShowDialog();
        } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void TrackInput(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is KeyEventArgs or MouseEventArgs or TextCompositionEventArgs)
            lastActivity = Environment.TickCount64;
    }
    private void CheckIdle(object? sender, EventArgs e)
    {
        if (vault is null || locking || modalDepth != 0) return;
        if (Environment.TickCount64 - lastActivity >= preferences.IdleMinutes * 60_000L) { LockNow(); return; }
        if (Environment.TickCount64 < nextBackupCheck) return;
        nextBackupCheck = Environment.TickCount64 + 60_000;
        if (!BackupSchedule.IsDue(preferences.BackupHours, lastAutomaticBackup, DateTimeOffset.UtcNow)) return;
        try {
            SaveLocalBackup(true);
            lastAutomaticBackup = DateTimeOffset.UtcNow;
            Journal.Write("automatic_backup_created");
            Status.Text = "Backup automático criado.";
        } catch (Exception) { Status.Text = "Falha no backup automático. Nova tentativa em um minuto."; }
    }
    private IDisposable PauseIdle()
    {
        modalDepth++;
        return new OnDispose(() => {
            modalDepth--;
            if (modalDepth == 0 && vault is not null && !locking && Environment.TickCount64 - lastActivity >= preferences.IdleMinutes * 60_000L)
                Dispatcher.BeginInvoke(new Action(() => CheckIdle(null, EventArgs.Empty)));
        });
    }
    private sealed class OnDispose(Action action) : IDisposable { public void Dispose() => action(); }
    private void Lock(object sender, RoutedEventArgs e) => LockNow();
    private void LockNow()
    {
        if (locking || vault is null) return;
        locking = true;
        try {
            vault.Dispose(); vault = null; records.Clear(); ClearEditor(); Search.Clear(); GuardFilter.SelectedIndex = 0; Refresh(); Root.IsEnabled = false;
            Status.Text = "Cofre bloqueado."; Journal.Write("vault_locked");
            if (!Unlock()) Close();
        } finally { locking = false; }
    }
    private void OpenMail(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        if (vault is null) return;
        var selected = records.FirstOrDefault(r => r.Id == editing);
        if (selected is null) { Status.Text = "Salve e selecione um registro antes de associar uma caixa."; return; }
        ShowMailbox(selected);
    }
    private void ShowMailbox(AccountRecord selected)
    {
        var window = new MailWindow(selected.Email, selected.MailboxFolder) { Owner = this };
        if (window.ShowDialog() != true || window.SavedFolder is not string path) return;
        try {
            if (records.Any(r => r.Id != selected.Id && string.Equals(r.MailboxFolder, path, StringComparison.OrdinalIgnoreCase))) {
                Status.Text = "Esta pasta já está associada a outro registro."; return;
            }
            var registration = window.SavedRegistration;
            Persist(records.Select(r => r.Id == selected.Id ? r with { MailboxFolder = path, Email = registration?.Inbox ?? r.Email, MailboxAccountId = registration?.AccountId ?? (string.Equals(path, r.MailboxFolder, StringComparison.OrdinalIgnoreCase) ? r.MailboxAccountId : "") } : r).ToList());
            if (registration is not null && editing == selected.Id) Email.Text = registration.Inbox;
            UpdateMailboxLabel(records.FirstOrDefault(r => r.Id == editing));
            Journal.Write("mailbox_linked"); Status.Text = registration is null ? "Referência local salva; identidade da caixa não verificada." : "Endereço, identificador e pasta salvos no cofre.";
        } catch (Exception) { Status.Text = "Não foi possível salvar a associação."; }
    }
    private void UpdateMailboxLabel(AccountRecord? record)
    {
        if (MailboxStatus is not null) MailboxStatus.Text = string.IsNullOrEmpty(record?.MailboxFolder) ? "Nenhuma pasta de caixa associada." : "Pasta associada (identidade não verificada).";
    }
    private void UnlinkMail(object sender, RoutedEventArgs e)
    {
        if (editing is not Guid id || vault is null) return;
        using var pause = PauseIdle();
        if (MessageBox.Show(this, "Remover apenas o vínculo local, sem apagar a caixa?", "Desvincular", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { Persist(records.Select(r => r.Id == id ? r with { MailboxFolder = "", MailboxAccountId = "" } : r).ToList()); UpdateMailboxLabel(records.FirstOrDefault(r => r.Id == editing)); Journal.Write("mailbox_unlinked"); }
        catch (Exception) { Status.Text = "Não foi possível remover a associação."; }
    }
    private void OpenMailDirectory(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        if (vault is null) return;
        var linked = records.Where(r => !string.IsNullOrEmpty(r.MailboxFolder)).OrderBy(r => r.Alias).ToArray();
        if (linked.Length == 0) { Status.Text = "Nenhuma caixa associada."; return; }
        var dialog = new Window { Owner = this, Title = "Caixas associadas (referências locais)", Width = 540, Height = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new DockPanel { Margin = new Thickness(12) };
        var list = new ListBox { ItemsSource = linked, DisplayMemberPath = nameof(AccountRecord.Alias), SelectedIndex = 0 };
        var open = new Button { Content = "Abrir caixa selecionada", Padding = new Thickness(8) };
        open.Click += (_, _) => { if (list.SelectedItem is AccountRecord) dialog.DialogResult = true; };
        DockPanel.SetDock(open, Dock.Bottom); panel.Children.Add(open); panel.Children.Add(list); dialog.Content = panel;
        if (dialog.ShowDialog() == true && list.SelectedItem is AccountRecord selected) ShowMailbox(selected);
    }
    private void UpdateIdleLabel() => IdleLabel.Text = $"Bloqueio: {preferences.IdleMinutes} min (fora de diálogos) | Backup automático: {(preferences.BackupHours == 0 ? "desativado" : $"a cada {preferences.BackupHours} h")}";
    private void LoadBackupSchedule()
    {
        try {
            Directory.CreateDirectory(BackupFolder);
            var latest = new DirectoryInfo(BackupFolder).EnumerateFiles("backup-auto-*.sbackup")
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            lastAutomaticBackup = latest is null ? null : new DateTimeOffset(latest.LastWriteTimeUtc);
        } catch (IOException) { lastAutomaticBackup = null; }
        catch (UnauthorizedAccessException) { lastAutomaticBackup = null; }
    }
    private void ChangePassword(object sender, RoutedEventArgs e)
    {
        if (vault is null) return;
        using var pause = PauseIdle();
        if (MessageBox.Show(this, "Os backups antigos continuam protegidos pela senha antiga. Guarde-a separadamente. Será criada uma cópia antes da alteração. Continuar?", "Alterar senha mestra", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var oldPassword = Prompt("Senha mestra atual");
        if (oldPassword is null) return;
        var newPassword = Prompt("Nova senha mestra", true);
        if (newPassword is null) return;
        if (oldPassword == newPassword) { Status.Text = "Escolha uma senha diferente."; return; }
        try {
            // Authenticate before creating a pre-change backup.
            var (verified, _) = Store.Open(oldPassword);
            verified.Dispose();
            SaveLocalBackup();
            var replacement = Store.ChangePassword(oldPassword, newPassword, records);
            vault.Dispose(); vault = replacement;
            Journal.Write("password_changed");
            Status.Text = "Senha alterada. Backups antigos exigem a senha anterior.";
        } catch (CryptographicException) { Status.Text = "Senha atual incorreta ou cofre adulterado."; }
        catch (Exception) { Status.Text = "Não foi possível alterar a senha mestra."; }
        finally { lastActivity = Environment.TickCount64; }
    }
    private void ExportAliases(object sender, RoutedEventArgs e)
    {
        if (vault is null) return;
        using var pause = PauseIdle();
        if (MessageBox.Show(this, "Exportar apenas apelidos em texto puro? O arquivo não será criptografado e pode revelar informações pessoais.", "Exportação", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var dialog = new SaveFileDialog { Filter = "JSON|*.json", FileName = "aliases.json" };
        if (dialog.ShowDialog(this) != true) return;
        try {
            if (Path.GetExtension(dialog.FileName) != ".json") throw new InvalidDataException();
            using var file = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(file, records.Select(r => r.Alias).ToArray());
            Journal.Write("aliases_exported"); Status.Text = "Apelidos exportados em texto puro.";
        } catch (Exception) { Status.Text = "Não foi possível exportar. Escolha um arquivo novo com extensão .json."; }
    }
    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        using var pause = PauseIdle();
        var dialog = new SettingsWindow(preferences, Browser.CoreWebView2 is not null, folder) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        try { dialog.Result.Save(folder); preferences = dialog.Result; nextBackupCheck = 0; UpdateIdleLabel(); lastActivity = Environment.TickCount64; Journal.Write("settings_saved"); Status.Text = "Configurações salvas."; }
        catch (Exception) { Status.Text = "Não foi possível salvar as configurações."; }
    }
    private void ShowAccounts(object sender, RoutedEventArgs e) { AccountsPanel.Visibility = Visibility.Visible; ToolsPanel.Visibility = Visibility.Collapsed; }
    private void ShowTools(object sender, RoutedEventArgs e) { AccountsPanel.Visibility = Visibility.Collapsed; ToolsPanel.Visibility = Visibility.Visible; }
    private void OpenRegistration(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://store.steampowered.com/join/") { UseShellExecute = true }); } catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void OpenGuard(object sender, RoutedEventArgs e) => Browser.CoreWebView2?.Navigate("https://help.steampowered.com/pt-br/");
}
