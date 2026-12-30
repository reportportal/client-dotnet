using FluentAssertions;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.ServiceFixture
{
    public class InfoTests : IClassFixture<BaseFixture>
    {
        private readonly BaseFixture _fixture;

        public InfoTests(BaseFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task ShouldReturnInfo()
        {
            var info = await _fixture.Service.Info.GetAsync();

            info.Should().NotBeNull();
        }
    }
}
