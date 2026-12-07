using BacpacExplorer.Core.Bacpac;

namespace BacpacExplorer.Core.Tests;

public sealed class BacpacReaderTests
{
    [Fact]
    public async Task ReadAsync_WrapsMalformedPackageErrorsWithUsefulContext()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var filePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bacpac");

        try
        {
            await File.WriteAllTextAsync(filePath, "not a package", cancellationToken);
            var exception = await Assert.ThrowsAsync<BacpacReadException>(() => new BacpacReader().ReadAsync(filePath, cancellationToken));

            Assert.Contains(Path.GetFileName(filePath), exception.Message);
            Assert.NotNull(exception.InnerException);
        }
        finally
        {
            File.Delete(filePath);
        }
    }
}
