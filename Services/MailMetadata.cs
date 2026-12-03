using System.IO;
using System.Text.Json;

namespace SteamAccountManager.Services;

public sealed record MailMetadata(string Sender, string Subject, DateTimeOffset? ReceivedAt)
{
    public string LocalDate => ReceivedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "—";
}

public static class MailMetadataParser
{
    public static IReadOnlyList<MailMetadata> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("methodResponses", out var responses) || responses.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Resposta JMAP inválida.");
        JsonElement? messages = null;
        foreach (var response in responses.EnumerateArray()) {
            if (response.ValueKind != JsonValueKind.Array || response.GetArrayLength() < 3)
                throw new InvalidDataException("Resposta JMAP inválida.");
            var method = response[0].GetString();
            if (method == "error") throw new InvalidDataException("O servidor retornou um erro JMAP.");
            if (method == "Email/get" && response[2].GetString() == "g0") {
                if (messages.HasValue || !response[1].TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Lista JMAP inválida.");
                messages = list;
            }
        }
        if (!messages.HasValue) throw new InvalidDataException("A resposta não contém mensagens.");
        var result = new List<MailMetadata>();
        foreach (var mail in messages.Value.EnumerateArray().Take(20)) {
            string sender = "(Desconhecido)";
            if (mail.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Array && from.GetArrayLength() > 0)
                sender = GetText(from[0], "email", sender);
            DateTimeOffset? date = DateTimeOffset.TryParse(GetText(mail, "receivedAt", ""), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed) ? parsed : null;
            result.Add(new MailMetadata(sender, GetText(mail, "subject", "(Sem assunto)"), date));
        }
        return result;
    }
    private static string GetText(JsonElement element, string name, string fallback)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return fallback;
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        return text.Length > 500 ? text[..500] : text;
    }
}
