namespace SteamAccountManager.Services;

public static class BackupSchedule
{
    public static bool IsDue(int hours, DateTimeOffset? last, DateTimeOffset now)
        => hours > 0 && LocalPreferences.AllowedBackupHours.Contains(hours)
           && (last is null || last.Value > now || now - last.Value >= TimeSpan.FromHours(hours));
}
