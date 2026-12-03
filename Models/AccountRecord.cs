namespace SteamAccountManager.Models;

public sealed record AccountRecord(Guid Id, string Alias, string Email, string GuardStatus, string Notes, string Group = "", string MailboxFolder = "", string MailboxAccountId = "")
{
    public static readonly string[] Statuses = ["Não informado", "Por e-mail", "Aplicativo móvel", "Pendente"];
}
