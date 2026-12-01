using System.Text.Json;
using KEYCE_KODER.AI;
using KEYCE_KODER.AI.Tools.Execution;

namespace KEYCE_KODER.Tests;

[TestClass]
public sealed class ShellExecuteToolTests
{
    private static AiToolContext CreateContext(out string directory)
    {
        directory = Path.Combine(Path.GetTempPath(), "KEYCE_KODER_TESTS", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return new AiToolContext(directory);
    }

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldReturnStdoutAndExitCode()
    {
        var context = CreateContext(out string directory);
        try
        {
            var tool = new ShellExecuteTool();
            var result = await tool.ExecuteAsync(
                Arguments("{\"program\":\"cmd.exe\",\"arguments\":[\"/c\",\"echo\",\"KEYCE\"]}"),
                context);

            Assert.IsTrue(result.Success, result.Message);
            StringAssert.Contains(result.Message, "Code de sortie : 0");
            StringAssert.Contains(result.Message, "KEYCE");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldReturnFailureExitCode()
    {
        var context = CreateContext(out string directory);
        try
        {
            var result = await new ShellExecuteTool().ExecuteAsync(
                Arguments("{\"program\":\"cmd.exe\",\"arguments\":[\"/c\",\"exit\",\"7\"]}"),
                context);

            Assert.IsFalse(result.Success);
            Assert.AreEqual("process_failed", result.ErrorCode);
            StringAssert.Contains(result.Message, "Code de sortie : 7");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldTimeoutAndStopProcess()
    {
        var context = CreateContext(out string directory);
        try
        {
            var result = await new ShellExecuteTool().ExecuteAsync(
                Arguments("{\"program\":\"cmd.exe\",\"arguments\":[\"/c\",\"ping\",\"127.0.0.1\",\"-n\",\"10\"],\"timeout_ms\":1000}"),
                context);

            Assert.IsFalse(result.Success);
            Assert.AreEqual("timeout", result.ErrorCode);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldRejectWorkingDirectoryOutsideProject()
    {
        var context = CreateContext(out string directory);
        try
        {
            var result = await new ShellExecuteTool().ExecuteAsync(
                Arguments("{\"program\":\"cmd.exe\",\"working_directory\":\"..\\outside\"}"),
                context);

            Assert.IsFalse(result.Success);
            Assert.AreEqual("access_denied", result.ErrorCode);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void AgentModelCatalog_ShouldOnlyValidateTestedQwenModels()
    {
        Assert.IsTrue(AgentModelCatalog.IsValidated("qwen3.5:latest"));
        Assert.IsTrue(AgentModelCatalog.IsValidated("qwen3.5:2b-q4_K_M"));
        Assert.IsFalse(AgentModelCatalog.IsValidated("qwen2.5-coder:latest"));
    }
}
