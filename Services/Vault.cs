using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using SteamAccountManager.Models;

namespace SteamAccountManager.Services;

public sealed class Vault : IDisposable
{
    private const int Iterations = 600_000;
    internal const int MaxBytes = 8 * 1024 * 1024;
    private const int MaxRecords = 10_000;
    private static readonly byte[] Aad = "SteamAccountManager/v1"u8.ToArray();
    private readonly byte[] key, salt;
    private bool disposed;
    private Vault(byte[] key, byte[] salt) { this.key = key; this.salt = salt; }
    public sealed record Envelope(int Version, byte[] Salt, byte[] Nonce, byte[] Tag, byte[] Ciphertext);

    public static Vault Create(string password)
    {
        if (password.Length < 12 || password.Length > 1024) throw new ArgumentException("Use uma senha de 12 a 1024 caracteres.");
        var salt = RandomNumberGenerator.GetBytes(16);
        return new Vault(Derive(password, salt), salt);
    }
    private static byte[] Derive(string password, byte[] salt)
    {
        if (password.Length > 1024) throw new ArgumentException("Senha muito longa.");
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
    }
    public static (Vault Session, List<AccountRecord> Records) Open(string path, string password)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("Cofre muito grande.");
        return OpenBytes(File.ReadAllBytes(path), password);
    }
    public static (Vault Session, List<AccountRecord> Records) OpenBytes(byte[] bytes, string password)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Cofre muito grande.");
        var env = JsonSerializer.Deserialize<Envelope>(bytes) ?? throw new InvalidDataException("Cofre inválido.");
        if (env.Version != 1 || env.Salt?.Length != 16 || env.Nonce?.Length != 12 || env.Tag?.Length != 16 || env.Ciphertext is null || env.Ciphertext.Length > MaxBytes)
            throw new InvalidDataException("Formato de cofre inválido ou incompatível.");
        var vault = new Vault(Derive(password, env.Salt), env.Salt);
        var plain = new byte[env.Ciphertext.Length];
        try {
            using var aes = new AesGcm(vault.key, 16);
            aes.Decrypt(env.Nonce, env.Ciphertext, env.Tag, plain, Aad);
            var records = JsonSerializer.Deserialize<List<AccountRecord>>(plain) ?? throw new InvalidDataException("Lista inválida.");
            records = records.Select(r => r is null ? r! : r with { Group = r.Group ?? "", MailboxFolder = r.MailboxFolder ?? "" }).ToList();
            Validate(records);
            return (vault, records);
        } catch { vault.Dispose(); throw; }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    public void Save(string path, IReadOnlyList<AccountRecord> records)
    {
        AtomicWrite(path, Encrypt(records));
    }
    public byte[] Encrypt(IReadOnlyList<AccountRecord> records)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Validate(records);
        var plain = JsonSerializer.SerializeToUtf8Bytes(records);
        try {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16]; var cipher = new byte[plain.Length];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plain, cipher, tag, Aad);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope(1, salt, nonce, tag, cipher));
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Limite de tamanho do cofre excedido.");
            return bytes;
        } finally { CryptographicOperations.ZeroMemory(plain); }
    }
    public static void Validate(IReadOnlyList<AccountRecord> records)
    {
        if (records.Count > MaxRecords) throw new InvalidDataException("Limite de registros excedido.");
        var ids = new HashSet<Guid>(); var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in records) {
            if (r is null || r.Id == Guid.Empty || !ids.Add(r.Id) || string.IsNullOrWhiteSpace(r.Alias) || r.Alias.Length > 100 || r.Alias != r.Alias.Trim() || !aliases.Add(r.Alias) || r.Email is null || r.Email.Length > 254 || r.Notes is null || r.Notes.Length > 1000 || r.Group is null || r.Group.Length > 80 || r.Group != r.Group.Trim() || (r.MailboxFolder is null || r.MailboxFolder.Length > 1024 || r.MailboxFolder.Any(char.IsControl)) || r.MailboxAccountId is null || r.MailboxAccountId.Length > 256 || r.MailboxAccountId.Any(char.IsControl) || !AccountRecord.Statuses.Contains(r.GuardStatus))
                throw new InvalidDataException("Registro inválido ou apelido duplicado.");
        }
    }
    private static void AtomicWrite(string path, byte[] bytes)
    {
        var full = Path.GetFullPath(path);
        var tmp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(bytes); stream.Flush(true); }
            File.Move(tmp, full, true);
        } finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public void Dispose() { if (!disposed) { CryptographicOperations.ZeroMemory(key); disposed = true; } }
}
