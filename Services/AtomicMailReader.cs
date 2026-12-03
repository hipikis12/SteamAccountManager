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
        var npx = Path.Combine(Path.GetDirectoryName(nodePath)!, "node_modules", "npm", "bin", "npx-cli.js");
        if (!File.Exists(npx)) throw new InvalidOperationException("O npx não foi encontrado na instalação escolhida.");
        var start = new ProcessStartInfo(nodePath) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath()
        };
        // Invoke npx through node, not cmd.exe; no shell interpolation or automatic installation.
        foreach (var arg in new[] { npx, "--no", "--offline", "--package=@atomicmail/agent-skill", "atomicmail", "jmap_request", "--credentials-dir", credentialsDir, "--ops", Operations }) start.ArgumentList.Add(arg);
        start.Environment.Remove("ATOMIC_MAIL_API_KEY");
        start.Environment.Remove("ATOMIC_MAIL_CREDENTIALS_DIR");
        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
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
            if (process.ExitCode != 0) throw new InvalidOperationException("O cliente Atomic Mail não concluiu a consulta. Confira a instalação, a conexão e a autorização da caixa.");
            return MailMetadataParser.Parse(await stdout);
        } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            throw new TimeoutException("Consulta interrompida: limite de tempo ou de resposta excedido.");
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
