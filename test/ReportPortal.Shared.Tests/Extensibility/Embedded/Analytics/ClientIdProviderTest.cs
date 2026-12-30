using FluentAssertions;
using ReportPortal.Shared.Extensibility.Embedded.Analytics;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Shared.Tests.Extensibility.Embedded.Analytics
{
    public class ClientIdProviderTest
    {
        private const string TEST_PROPERTY = "test.property=555\n";

        [Fact]
        public async Task GetClientIdShouldReturnSameIdForTwoCalls()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId1 = await GetClientIdAsync(propertiesFile.FilePath);
                string clientId2 = await GetClientIdAsync(propertiesFile.FilePath);

                clientId2.Should().BeEquivalentTo(clientId1);
            }
        }

        [Fact]
        public async Task GetClientIdShouldReturnDifferentIdsIfStoreFileRemoved()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId1 = await GetClientIdAsync(propertiesFile.FilePath);
                File.Delete(propertiesFile.FilePath);
                string clientId2 = await GetClientIdAsync(propertiesFile.FilePath);

                clientId2.Should().NotBeEquivalentTo(clientId1);
            }
        }

        [Fact]
        public async Task GetClientIdShouldReturnUuid()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId = await GetClientIdAsync(propertiesFile.FilePath);
                Guid.Parse(clientId).Should().NotBeEmpty();
            }
        }

        [Fact]
        public async Task GetClientIdShouldSaveIdToPropertyFile()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId = await GetClientIdAsync(propertiesFile.FilePath);
                string content;
                using (var reader = new StreamReader(propertiesFile.FilePath))
                {
                    content = await reader.ReadToEndAsync();
                }
                content.Should().NotBeNull().And.MatchRegex($@"client.id\s*=\s*{clientId}");
            }
        }

        [Fact]
        public async Task GetClientIdShouldReadIdFromPropertyFile()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId = Guid.NewGuid().ToString();
                using (var writer = new StreamWriter(propertiesFile.FilePath))
                {
                    await writer.WriteAsync($"client.id={clientId}\n");
                }
                string actualClientId = await GetClientIdAsync(propertiesFile.FilePath);
                actualClientId.Should().BeEquivalentTo(clientId);
            }
        }

        [Fact]
        public async Task GetClientIdShouldReadIdFromPropertyFileIfNotEmptyAndIdIsTheFirstLine()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId = Guid.NewGuid().ToString();
                using (var writer = new StreamWriter(propertiesFile.FilePath))
                {
                    await writer.WriteAsync($"client.id={clientId}\n" + TEST_PROPERTY);
                }
                string actualClientId = await GetClientIdAsync(propertiesFile.FilePath);
                actualClientId.Should().BeEquivalentTo(clientId);
            }
        }

        [Fact]
        public async Task GetClientIdShouldReadIdFromPropertyFileIfNotEmptyAndIdIsNotTheFirstLine()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                string clientId = Guid.NewGuid().ToString();
                using (var writer = new StreamWriter(propertiesFile.FilePath))
                {
                    await writer.WriteAsync(TEST_PROPERTY + $"client.id={clientId}\n");
                }
                string actualClientId = await GetClientIdAsync(propertiesFile.FilePath);
                actualClientId.Should().BeEquivalentTo(clientId);
            }
        }

        [Fact]
        public async Task GetClientIdShouldWriteIdToPropertyFileIfNotEmpty()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                using (var writer = new StreamWriter(propertiesFile.FilePath))
                {
                    await writer.WriteAsync(TEST_PROPERTY);
                }
                string clientId = await GetClientIdAsync(propertiesFile.FilePath);
                string content;
                using (var reader = new StreamReader(propertiesFile.FilePath))
                {
                    content = await reader.ReadToEndAsync();
                }
                content.Should().NotBeNull().And.MatchRegex(TEST_PROPERTY + $@"client.id\s*=\s*{clientId}");
            }
        }

        [Fact]
        public async Task GetClientIdShouldPreserveExistingPropertyWithoutTrailingNewline()
        {
            using (var propertiesFile = new TemporaryPropertiesFile())
            {
                File.WriteAllText(propertiesFile.FilePath, "test.property=555");

                string clientId = await GetClientIdAsync(propertiesFile.FilePath);
                string content = File.ReadAllText(propertiesFile.FilePath);

                content.Should().Be($"test.property=555\nclient.id = {clientId}\n");
            }
        }

        [Fact]
        public void ShouldRejectNullPropertiesFilePath()
        {
            Action act = () => new ClientIdProvider(null);

            act.Should().Throw<ArgumentNullException>().WithParameterName("propertiesFilePath");
        }

        private static Task<string> GetClientIdAsync(string propertiesFilePath)
        {
            return new ClientIdProvider(propertiesFilePath).GetClientIdAsync();
        }

        private sealed class TemporaryPropertiesFile : IDisposable
        {
            private readonly string _directoryPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

            public string FilePath => Path.Combine(_directoryPath, "rp.properties");

            public TemporaryPropertiesFile()
            {
                Directory.CreateDirectory(_directoryPath);
            }

            public void Dispose()
            {
                if (Directory.Exists(_directoryPath))
                {
                    Directory.Delete(_directoryPath, recursive: true);
                }
            }
        }
    }
}
