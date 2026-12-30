using FluentAssertions;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.ServiceFixture
{
    public class ServiceInfoTests : IClassFixture<BaseFixture>
    {
        private readonly BaseFixture _fixture;

        public ServiceInfoTests(BaseFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task ShouldReturnServiceInfo()
        {
            var info = await _fixture.Service.ServiceInfo.GetAsync();

            info.Should().NotBeNull();
        }
    }
}
