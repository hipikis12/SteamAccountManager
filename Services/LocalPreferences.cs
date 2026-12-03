using System.IO;
using System.Text.Json;

namespace SteamAccountManager.Services;

public sealed record LocalPreferences(int IdleMinutes = 5, int BackupHours = 0)
{
    public static readonly int[] AllowedBackupHours = [0, 1, 6, 12, 24];
    public static readonly int[] AllowedMinutes = [1, 3, 5, 10, 15];
    public static LocalPreferences Load(string folder)
    {
        try {
            var path = Path.Combine(folder, "settings.json");
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return new();
            var value = JsonSerializer.Deserialize<LocalPreferences>(File.ReadAllText(path));
            return value is not null && AllowedMinutes.Contains(value.IdleMinutes) && AllowedBackupHours.Contains(value.BackupHours) ? value : new();
        } catch (Exception) { return new(); }
    }
    public void Save(string folder)
    {
        if (!AllowedMinutes.Contains(IdleMinutes) || !AllowedBackupHours.Contains(BackupHours)) throw new InvalidDataException("Tempo de bloqueio inválido.");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.json");
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(tmp, JsonSerializer.Serialize(this)); File.Move(tmp, path, true); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
