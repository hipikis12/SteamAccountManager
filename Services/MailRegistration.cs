using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SteamAccountManager.Services;

// Only the documented non-secret fields are kept. Never log the original response.
public sealed record MailRegistration(string Inbox, string AccountId)
{
    public static bool IsUsername(string name) => Regex.IsMatch(name, @"\A[a-zA-Z0-9_]{5,21}\z", RegexOptions.CultureInvariant);
    public static MailRegistration Parse(string json, string username)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("inbox", out var inbox) || inbox.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("accountId", out var id) || id.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Resposta de registro invalida.");
        var address = inbox.GetString() ?? "";
        var accountId = id.GetString() ?? "";
        if (!string.Equals(address, username + "@atomicmail.ai", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(accountId) || accountId.Length > 256 || accountId.Any(char.IsControl))
            throw new InvalidDataException("Identidade da caixa invalida.");
        return new(address, accountId);
    }
}
