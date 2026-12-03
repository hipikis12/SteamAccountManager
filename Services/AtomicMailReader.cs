using System.Diagnostics;
using System.IO;
using System.Text;

namespace SteamAccountManager.Services;

public static class AtomicMailReader
{
    private const string Operations = """
    [["Email/query",{"accountId":"$ACCOUNT_ID","filter":{"inMailbox":"$INBOX_MAILBOX_ID"},"sort":[{"property":"receivedAt","isAscending":false}],"limit":20},"q0"],["Email/get",{"accountId":"$ACCOUNT_ID","#ids":{"resultOf":"q0","name":"Email/query","path":"/ids"},"properties":["from","subject","receivedAt"]},"g0"]]
    """;
    public static string DefaultNode => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");

    public static async Task<IReadOnlyList<MailMetadata>> ReadAsync(string nodePath, string credentialsDir, CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(nodePath) || !File.Exists(nodePath) || !Path.GetFileName(nodePath).Equals("node.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Selecione o node.exe de uma instalação confiável do Node.js.");
        if (!Path.IsPathFullyQualified(credentialsDir) || !File.Exists(Path.Combine(credentialsDir, "credentials.json")))
            throw new InvalidOperationException("Selecione a pasta de uma caixa Atomic Mail existente e autorizada.");
        return MailMetadataParser.Parse(await InvokeAsync(nodePath, credentialsDir, ["jmap_request", "--ops", Operations], 45, cancellationToken));
    }

    public static async Task<MailRegistration> RegisterAsync(string nodePath, string credentialsDir, string username, string watch, CancellationToken cancellationToken)
    {
        if (!MailRegistration.IsUsername(username) || watch is not ("scheduled" or "on-demand")) throw new InvalidOperationException("Nome ou modo de consulta invalido.");
        if (!Path.IsPathFullyQualified(credentialsDir) || !Directory.Exists(credentialsDir) || Directory.EnumerateFileSystemEntries(credentialsDir).Any()) throw new InvalidOperationException("Selecione uma pasta nova e vazia para esta caixa.");
        var response = await InvokeAsync(nodePath, credentialsDir, ["register", "--username", username, "--watch", watch], 180, cancellationToken);
        if (!File.Exists(Path.Combine(credentialsDir, "credentials.json"))) throw new InvalidDataException("Credenciais nao encontradas apos registro.");
        return MailRegistration.Parse(response, username);
    }

    private static async Task<string> InvokeAsync(string nodePath, string credentialsDir, string[] operation, int seconds, CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(nodePath) || !File.Exists(nodePath) || !Path.GetFileName(nodePath).Equals("node.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Selecione um node.exe confiavel.");
        var npx = Path.Combine(Path.GetDirectoryName(nodePath)!, "node_modules", "npm", "bin", "npx-cli.js");
        if (!File.Exists(npx)) throw new InvalidOperationException("O npx não foi encontrado na instalação escolhida.");
        var start = new ProcessStartInfo(nodePath) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath()
        };
        // Invoke npx through node, not cmd.exe; no shell interpolation or automatic installation.
        foreach (var arg in new[] { npx, "--no", "--offline", "--package=@atomicmail/agent-skill", "atomicmail" }.Concat(operation).Concat(new[] { "--credentials-dir", credentialsDir })) start.ArgumentList.Add(arg);
        start.Environment.Remove("ATOMIC_MAIL_API_KEY");
        start.Environment.Remove("ATOMIC_MAIL_CREDENTIALS_DIR");
        start.Environment.Remove("ATOMIC_MAIL_INBOX_DOMAIN");
        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        var token = timeout.Token;
        if (!process.Start()) throw new InvalidOperationException("Não foi possível iniciar o cliente Atomic Mail.");
        using var registration = token.Register(() => Stop(process));
        try {
            var stdout = ReadBoundedAsync(process.StandardOutput, 256 * 1024, token);
            var stderr = DrainAsync(process.StandardError, token);
            // A reader exceeding its limit cancels the process rather than blocking on a full pipe.
            _ = stdout.ContinueWith(_ => { try { timeout.Cancel(); } catch (ObjectDisposedException) { } }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(token));
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new InvalidOperationException("O cliente Atomic Mail não concluiu a operação. Confira a instalação, a conexão e a autorização da caixa.");
            return await stdout;
        } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            throw new TimeoutException("Operação interrompida: limite de tempo ou de resposta excedido.");
        } finally { Stop(process); }
    }
    private static void Stop(Process process) { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
    private static async Task<string> ReadBoundedAsync(StreamReader reader, int max, CancellationToken token)
    {
        var buffer = new char[4096]; var output = new StringBuilder();
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) > 0) {
            if (output.Length + count > max) throw new InvalidDataException("Resposta maior que o limite permitido.");
            output.Append(buffer, 0, count);
        }
        return output.ToString();
    }
    private static async Task DrainAsync(StreamReader reader, CancellationToken token)
    {
        var buffer = new char[4096];
        while (await reader.ReadAsync(buffer.AsMemory(), token) > 0) { }
    }
}
