using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class JsonFileTests
{
    [Fact]
    public async Task WriteAsync_allows_concurrent_writes_to_same_path()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dodalu-json-file-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");

        try
        {
            var writes = Enumerable.Range(0, 25)
                .Select(index => JsonFile.WriteAsync(path, new JsonFilePayload(index, new string('x', 4096))))
                .ToArray();

            await Task.WhenAll(writes);

            var written = await JsonFile.ReadAsync<JsonFilePayload>(path);

            Assert.NotNull(written);
            Assert.InRange(written.Index, 0, 24);
            Assert.Equal(4096, written.Body.Length);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private sealed record JsonFilePayload(int Index, string Body);
}
