namespace KEYCE_KODER.AI;

public static class AgentModelCatalog
{
    private static readonly HashSet<string> ValidatedModels = new(StringComparer.OrdinalIgnoreCase)
    {
        "qwen3.5:2b-q4_K_M",
        "qwen3.5:4b-mtp-q8_0",
        "qwen3.5:latest"
    };

    public static bool IsValidated(string? model) =>
        !string.IsNullOrWhiteSpace(model) && ValidatedModels.Contains(model);

    public static IReadOnlyCollection<string> GetValidatedModels() => ValidatedModels.ToArray();
}
