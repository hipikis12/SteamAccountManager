using System.IO;
using Microsoft.Data.Sqlite;
using SteamAccountManager.Models;

namespace SteamAccountManager.Services;

// SQLite stores one authenticated encrypted snapshot, never individual plaintext fields.
public sealed class SqliteVaultStore(string path)
{
    private readonly string file = Path.GetFullPath(path);
    public bool Exists => File.Exists(file);
    private static SqliteConnection Connect(string filename, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = filename, Mode = mode, Pooling = false, DefaultTimeout = 5
        }.ToString());
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }
    public (Vault Session, List<AccountRecord> Records) Open(string password)
    {
        using var connection = Connect(file, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT length(envelope) FROM vault_snapshot WHERE id = 1";
        if (command.ExecuteScalar() is not long size || size < 1 || size > Vault.MaxBytes)
            throw new InvalidDataException("Snapshot ausente ou inválido.");
        command.CommandText = "SELECT envelope FROM vault_snapshot WHERE id = 1";
        if (command.ExecuteScalar() is not byte[] bytes) throw new InvalidDataException("Snapshot inválido.");
        return Vault.OpenBytes(bytes, password);
    }
    public void Initialize(Vault vault, IReadOnlyList<AccountRecord> records)
    {
        if (Exists) throw new IOException("Banco já existente.");
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var connection = Connect(temp, SqliteOpenMode.ReadWriteCreate)) {
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE vault_snapshot (id INTEGER PRIMARY KEY CHECK(id = 1), envelope BLOB NOT NULL)";
                command.ExecuteNonQuery();
                Write(connection, vault.Encrypt(records), true);
            }
            File.Move(temp, file, false);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public void Save(Vault vault, IReadOnlyList<AccountRecord> records)
    {
        var bytes = vault.Encrypt(records);
        using var connection = Connect(file, SqliteOpenMode.ReadWrite);
        Write(connection, bytes, false);
    }
    // Verify the old password before replacing the encrypted snapshot atomically.
    public Vault ChangePassword(string currentPassword, string newPassword, IReadOnlyList<AccountRecord> records)
    {
        var (verified, _) = Open(currentPassword);
        using (verified) {
            var replacement = Vault.Create(newPassword);
            try { Save(replacement, records); return replacement; }
            catch { replacement.Dispose(); throw; }
        }
    }
    private static void Write(SqliteConnection connection, byte[] bytes, bool insert)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = insert ? "INSERT INTO vault_snapshot (id, envelope) VALUES (1, $data)" : "UPDATE vault_snapshot SET envelope = $data WHERE id = 1";
        command.Parameters.Add("$data", SqliteType.Blob).Value = bytes;
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Snapshot ausente.");
        transaction.Commit();
    }
}
