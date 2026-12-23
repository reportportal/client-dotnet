using FluentAssertions;
using ReportPortal.Client.Abstractions;
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.ServiceFixture
{
    public class ServiceInfoTests
    {
        [Theory]
        [InlineData("http://rp.epam.com", "http://rp.epam.com/api/info")]
        [InlineData("http://rp.epam.com/api/v1", "http://rp.epam.com/api/info")]
        public async Task ShouldRequestApiInfoEndpointAndParseInstance(string baseUrl, string expectedRequestUrl)
        {
            var handler = new StubHttpMessageHandler(
                "{\"build\":{\"version\":\"5.0.0\"},\"extensions\":{\"result\":{\"server.details.instance\":\"abc-123\"}}}");

            IClientService service = new Service(new Uri(baseUrl), "project", "token", new StubHttpClientFactory(new Uri(baseUrl), handler));
            var serviceWithInfo = service.Should().BeAssignableTo<IClientServiceWithServiceInfo>().Subject;

            var info = await serviceWithInfo.ServiceInfo.GetAsync();

            handler.LastRequest.Method.Should().Be(HttpMethod.Get);
            handler.LastRequest.RequestUri?.ToString().Should().Be(expectedRequestUrl);
            info.Extensions.Result.Instance.Should().Be("abc-123");
        }

        [Fact]
        public async Task ShouldTolerateMissingExtensions()
        {
            var handler = new StubHttpMessageHandler("{\"build\":{\"version\":\"5.0.0\"}}");

            var service = new Service(new Uri("http://rp.epam.com"), "project", "token", new StubHttpClientFactory(new Uri("http://rp.epam.com"), handler));

            var info = await service.ServiceInfo.GetAsync();

            info.Should().NotBeNull();
            info.Extensions.Should().BeNull();
        }

        private class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly Uri _baseUri;
            private readonly HttpMessageHandler _handler;

            public StubHttpClientFactory(Uri baseUri, HttpMessageHandler handler)
            {
                _baseUri = baseUri;
                _handler = handler;
            }

            public HttpClient Create() => new HttpClient(_handler) { BaseAddress = _baseUri };
        }

        private class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly string _responseJson;

            public StubHttpMessageHandler(string responseJson) => _responseJson = responseJson;

            public HttpRequestMessage LastRequest { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                LastRequest = request;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new StringContent(_responseJson, Encoding.UTF8, "application/json")
                });
            }
        }
    }
}
