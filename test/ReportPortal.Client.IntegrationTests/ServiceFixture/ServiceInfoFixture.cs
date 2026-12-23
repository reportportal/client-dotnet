using FluentAssertions;
using ReportPortal.Client.Abstractions;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.ServiceFixture
{
    public class ServiceInfoFixture : IClassFixture<BaseFixture>
    {
        private Service Service { get; }

        public ServiceInfoFixture(BaseFixture baseFixture)
        {
            Service = baseFixture.Service;
        }

        [Fact]
        public async Task GetServiceInfo()
        {
            IClientService service = Service;
            var serviceWithInfo = service.Should().BeAssignableTo<IClientServiceWithServiceInfo>().Subject;

            var info = await serviceWithInfo.ServiceInfo.GetAsync();

            info.Should().NotBeNull();
            info.Extensions.Should().NotBeNull();
            info.Extensions.Result.Should().NotBeNull();
            info.Extensions.Result.Instance.Should().NotBeNullOrWhiteSpace();
        }
    }
}
