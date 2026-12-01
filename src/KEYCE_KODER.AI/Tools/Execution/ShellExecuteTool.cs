using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using KEYCE_KODER.AI.Tools.Contracts;

namespace KEYCE_KODER.AI.Tools.Execution;

/// <summary>
/// Exécute un programme avec des arguments séparés. Aucun shell n'est invoqué.
/// </summary>
public sealed class ShellExecuteTool : IAiTool
{
    public const int DefaultTimeoutMs = 30_000;
    public const int MaxTimeoutMs = 120_000;
    public const int MaxOutputCharacters = 16_000;

    public AiToolDefinition Definition { get; } = new(
        "shell_execute",
        "Exécute un programme Windows avec des arguments séparés dans le projet. N'utilise pas de shell et nécessite une confirmation.",
        true,
        new
        {
            type = "object",
            required = new[] { "program" },
            properties = new
            {
                program = new { type = "string", description = "Nom ou chemin du programme à lancer, par exemple python ou dotnet." },
                arguments = new { type = "array", items = new { type = "string" }, description = "Arguments séparés, sans concaténation de commande." },
                working_directory = new { type = "string", description = "Dossier relatif au projet. Défaut : racine du projet." },
                timeout_ms = new { type = "integer", description = "Délai maximal entre 1000 et 120000 ms. Défaut : 30000." }
            }
        });

    public async Task<AiToolResult> ExecuteAsync(JsonElement arguments, AiToolContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (arguments.ValueKind != JsonValueKind.Object)
            return Failure("Les arguments doivent être un objet JSON.", "invalid_arguments");

        if (!arguments.TryGetProperty("program", out var programElement) ||
            programElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(programElement.GetString()))
            return Failure("Le programme à exécuter est obligatoire.", "missing_program");

        string program = programElement.GetString()!;
        if (Path.IsPathRooted(program))
            return Failure("Les chemins absolus de programme ne sont pas autorisés.", "access_denied");

        if (program.Contains(Path.DirectorySeparatorChar) || program.Contains(Path.AltDirectorySeparatorChar))
        {
            string programPath = context.ResolveProjectPath(program);
            if (!File.Exists(programPath))
                return Failure("Le programme relatif au projet n'existe pas.", "program_not_found");
            program = programPath;
        }

        var argumentList = new List<string>();
        if (arguments.TryGetProperty("arguments", out var argumentsElement))
        {
            if (argumentsElement.ValueKind != JsonValueKind.Array)
                return Failure("arguments doit être un tableau de chaînes.", "invalid_arguments");
            foreach (var item in argumentsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    return Failure("Chaque argument doit être une chaîne.", "invalid_arguments");
                argumentList.Add(item.GetString() ?? string.Empty);
            }
        }

        int timeoutMs = DefaultTimeoutMs;
        if (arguments.TryGetProperty("timeout_ms", out var timeoutElement))
        {
            if (timeoutElement.ValueKind != JsonValueKind.Number || !timeoutElement.TryGetInt32(out timeoutMs) || timeoutMs < 1_000 || timeoutMs > MaxTimeoutMs)
                return Failure($"timeout_ms doit être compris entre 1000 et {MaxTimeoutMs}.", "invalid_timeout");
        }

        string workingDirectory = context.ProjectRoot;
        if (arguments.TryGetProperty("working_directory", out var directoryElement))
        {
            if (directoryElement.ValueKind != JsonValueKind.String)
                return Failure("working_directory doit être une chaîne.", "invalid_working_directory");
            string relativeDirectory = directoryElement.GetString() ?? string.Empty;
            workingDirectory = string.IsNullOrWhiteSpace(relativeDirectory) || relativeDirectory == "."
                ? context.ProjectRoot
                : context.ResolveProjectPath(relativeDirectory);
            if (!Directory.Exists(workingDirectory))
                return Failure("Le dossier de travail n'existe pas.", "directory_not_found");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo
        {
            FileName = program,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string argument in argumentList)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
                return Failure("Le processus n'a pas pu démarrer.", "start_failed");

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linkedCts.CancelAfter(timeoutMs);
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(linkedCts.Token);
            Task<string> stderrTask = process.StandardError.ReadToEndAsync(linkedCts.Token);
            try
            {
                await process.WaitForExitAsync(linkedCts.Token);
                string stdout = await stdoutTask;
                string stderr = await stderrTask;
                return new AiToolResult(process.ExitCode == 0, FormatResult(process.ExitCode, stdout, stderr), process.ExitCode == 0 ? null : "process_failed");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return Failure($"La commande a dépassé le délai maximal de {timeoutMs} ms et a été arrêtée.", "timeout");
            }
            catch
            {
                TryKill(process);
                throw;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw;
        }
        catch (Win32Exception ex)
        {
            return Failure($"Impossible de démarrer '{program}' : {ex.Message}", "start_failed");
        }
    }

    private static string FormatResult(int exitCode, string stdout, string stderr)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Code de sortie : {exitCode}");
        builder.AppendLine("Sortie standard :");
        builder.AppendLine(TrimOutput(stdout));
        builder.AppendLine("Erreurs :");
        builder.AppendLine(TrimOutput(stderr));
        return builder.ToString();
    }

    private static string TrimOutput(string value)
    {
        if (value.Length <= MaxOutputCharacters) return value;
        return value[..MaxOutputCharacters] + Environment.NewLine + "[Sortie tronquée par KEYCE KODER.]";
    }

    private static AiToolResult Failure(string message, string code) => new(false, message, code);

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
