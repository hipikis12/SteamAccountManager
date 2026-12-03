using System.IO;

namespace SteamAccountManager.Services;

// Only fixed event names; no exception text, account names, paths, or mail content.
public sealed class ActivityJournal(string folder)
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) {
        "vault_opened", "vault_locked", "record_saved", "record_removed", "backup_created", "mailbox_linked", "mailbox_unlinked", "settings_saved", "password_changed", "automatic_backup_created", "aliases_exported"
    };
    public void Write(string eventName)
    {
        if (!Allowed.Contains(eventName)) return;
        try {
            var path = Path.Combine(folder, "activity.log");
            Directory.CreateDirectory(folder);
            if (File.Exists(path) && new FileInfo(path).Length >= 128 * 1024)
                File.Move(path, path + ".old", true);
            File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {eventName}{Environment.NewLine}");
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
