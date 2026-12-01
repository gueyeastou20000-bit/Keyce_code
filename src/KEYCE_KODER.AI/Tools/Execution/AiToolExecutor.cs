
using KEYCE_KODER.AI.Tools.Contracts;

namespace KEYCE_KODER.AI.Tools.Execution;

public sealed class AiToolExecutor
{
    private readonly AiToolRegistry _registry;

    private readonly Func<
        AiToolDefinition,
        AiToolRequest,
        CancellationToken,
        Task<AiToolConfirmationDecision>> _confirmationHandler;

    public AiToolExecutor(
        AiToolRegistry registry,
            Func<
            AiToolDefinition,
            AiToolRequest,
            CancellationToken,
            Task<bool>> confirmationHandler)
        : this(
            registry,
            async (definition, request, cancellationToken) =>
                await confirmationHandler(definition, request, cancellationToken)
                    ? AiToolConfirmationDecision.Accepted
                    : AiToolConfirmationDecision.Denied)
    {
        ArgumentNullException.ThrowIfNull(confirmationHandler);
    }

    private AiToolExecutor(
        AiToolRegistry registry,
        Func<
            AiToolDefinition,
            AiToolRequest,
            CancellationToken,
            Task<AiToolConfirmationDecision>> confirmationHandler)
    {
        _registry = registry ??
            throw new ArgumentNullException(nameof(registry));

        _confirmationHandler = confirmationHandler ??
            throw new ArgumentNullException(nameof(confirmationHandler));
    }

    public static AiToolExecutor WithDecisionHandler(
        AiToolRegistry registry,
        Func<AiToolDefinition, AiToolRequest, CancellationToken,
            Task<AiToolConfirmationDecision>> confirmationHandler)
    {
        return new AiToolExecutor(registry, confirmationHandler);
    }

    public async Task<AiToolResult> ExecuteAsync(
        AiToolRequest request,
        AiToolContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        if (!_registry.TryGetTool(request.ToolName, out IAiTool? tool) ||
            tool is null)
        {
            return new AiToolResult(
                false,
                $"Outil inconnu : {request.ToolName}",
                "tool_not_found");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (tool.Definition.RequiresConfirmation)
            {
                AiToolConfirmationDecision decision = await _confirmationHandler(
                    tool.Definition,
                    request,
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                if (decision != AiToolConfirmationDecision.Accepted)
                {
                    string errorCode = decision switch
                    {
                        AiToolConfirmationDecision.Expired => "confirmation_expired",
                        AiToolConfirmationDecision.Cancelled => "confirmation_cancelled",
                        _ => "confirmation_denied"
                    };

                    string message = decision switch
                    {
                        AiToolConfirmationDecision.Expired => "La confirmation a expiré. L'opération n'a pas été exécutée.",
                        AiToolConfirmationDecision.Cancelled => "La confirmation a été annulée. L'opération n'a pas été exécutée.",
                        _ => "L'utilisateur a refusé cette opération."
                    };

                    return new AiToolResult(
                        false,
                        message,
                        errorCode);
                }
            }

            return await tool.ExecuteAsync(
                request.Arguments,
                context,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            return new AiToolResult(
                false,
                "L'opération a été annulée.",
                "cancelled");
        }
        catch (UnauthorizedAccessException ex)
        {
            return new AiToolResult(
                false,
                ex.Message,
                "access_denied");
        }
        catch (Exception)
        {
            return new AiToolResult(
                false,
                "Une erreur est survenue pendant l'exécution de l'outil.",
                "execution_failed");
        }
    }
}
