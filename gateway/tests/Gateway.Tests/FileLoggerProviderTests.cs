using Microsoft.Extensions.Logging;

namespace Gateway.Tests;

public sealed class FileLoggerProviderTests
{
    [Fact]
    public void Writes_formatted_log_line_to_file()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gateway-{Guid.NewGuid():N}.log");

        try
        {
            using (var provider = new FileLoggerProvider(path))
            {
                var logger = provider.CreateLogger("Gateway.Tests");
                logger.LogInformation("state={State}", "vacant");
            }

            var text = File.ReadAllText(path);
            Assert.Contains("[Information]", text);
            Assert.Contains("Gateway.Tests", text);
            Assert.Contains("state=vacant", text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Appends_to_existing_file()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gateway-{Guid.NewGuid():N}.log");

        try
        {
            File.WriteAllText(path, "existing\n");

            using (var provider = new FileLoggerProvider(path))
            {
                provider.CreateLogger("Test").LogWarning("second");
            }

            var lines = File.ReadAllLines(path);
            Assert.Equal("existing", lines[0]);
            Assert.Contains("second", lines[^1]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
