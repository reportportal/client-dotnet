using FluentAssertions;
using Moq;
using Moq.Protected;
using ReportPortal.Shared.Extensibility.Embedded.Analytics;
using ReportPortal.Shared.Extensibility.ReportEvents;
using ReportPortal.Shared.Extensibility.ReportEvents.EventArgs;
using ReportPortal.Shared.Reporter;
using ReportPortal.Shared.Tests.Helpers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace ReportPortal.Shared.Tests.Extensibility.Embedded.Analytics
{
    public class AnalyticsReportEventsObserverTest
    {
        [Fact]
        public void ShouldHaveCorrectFormat()
        {
            var httpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);
            var clientIdProvider = new Mock<IClientIdProvider>();
            clientIdProvider.Setup(p => p.GetClientIdAsync()).ReturnsAsync("test-client-id");
            var analyticsObserver = new AnalyticsReportEventsObserver(httpHandler, clientIdProvider.Object);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();

            var request = httpHandler.Requests.Should().ContainSingle().Subject;
            request.Method.Should().Be(HttpMethod.Post);
            request.Uri.GetLeftPart(UriPartial.Path).Should().Be("https://www.google-analytics.com/mp/collect");

            var queryParams = HttpUtility.ParseQueryString(request.Uri.Query);
            queryParams["measurement_id"].Should().StartWith("G-");
            queryParams["api_secret"].Should().NotBeNullOrEmpty();

            request.ContentType.Should().StartWith("application/json");
            request.Content.Should().Contain("\"client_id\":\"test-client-id\"");
            request.Content.Should().Contain("\"events\":[{\"");
            request.Content.Should().Contain("\"params\":{\"");

            clientIdProvider.Verify(p => p.GetClientIdAsync(), Times.Once());
        }

        [Fact]
        public void ShouldDisposeProvidedHttpHandler()
        {
            var handler = new Mock<HttpMessageHandler>();
            var observer = new AnalyticsReportEventsObserver(handler.Object);

            observer.Dispose();

            handler.Protected().Verify("Dispose", Times.Once(), new object[] { true });
        }

        [Fact]
        public void ShouldRejectNullClientIdProvider()
        {
            using (var handler = new RecordingHttpMessageHandler(HttpStatusCode.OK))
            {
                Action act = () => new AnalyticsReportEventsObserver(handler, null);

                act.Should().Throw<ArgumentNullException>().WithParameterName("clientIdProvider");
            }
        }

        [Fact]
        public void ShouldNotThrow()
        {
            var httpHandler = new RecordingHttpMessageHandler(HttpStatusCode.InternalServerError);
            var clientIdProvider = new Mock<IClientIdProvider>();
            clientIdProvider.Setup(p => p.GetClientIdAsync()).ReturnsAsync("test-client-id");
            var analyticsObserver = new AnalyticsReportEventsObserver(httpHandler, clientIdProvider.Object);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();

            httpHandler.Requests.Should().ContainSingle();
        }

        [Fact]
        public void ShouldDefineConsumer()
        {
            AnalyticsReportEventsObserver.DefineConsumer("agent1", "5.0");

            AnalyticsReportEventsObserver.AgentName.Should().Be("agent1");
            AnalyticsReportEventsObserver.AgentVersion.Should().Be("5.0");
        }

        [Fact]
        public void ShouldDefineConsumerWithEmptyAgentName()
        {
            AnalyticsReportEventsObserver.DefineConsumer(null);

            AnalyticsReportEventsObserver.AgentName.Should().Be("ReportPortal.Shared.Tests");
            AnalyticsReportEventsObserver.AgentVersion.Should().Be("1.0.0");
        }

        [Fact]
        public void ShouldThrowIfEventsSourceIsNull()
        {
            var ga = new AnalyticsReportEventsObserver();

            Action act = () => ga.Initialize(reportEventsSource: null);

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void ShouldBeSilentIfLaunchIsNotStartedButFinished()
        {
            var ga = new AnalyticsReportEventsObserver();

            var launchReporter = new Mock<ILaunchReporter>();

            var source = new Mock<IReportEventsSource>();

            ga.Initialize(source.Object);

            source.Raise(es => es.OnAfterLaunchFinished += null, launchReporter.Object, new AfterLaunchFinishedEventArgs(null, null));
        }

        [Fact]
        public void ShouldDispose()
        {
            var ga = new AnalyticsReportEventsObserver();

            ga.Initialize(new ReportEventsSource());

            ga.Dispose();
        }

        private sealed class RecordingHttpMessageHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode _statusCode;
            private readonly ConcurrentQueue<RecordedRequest> _requests = new ConcurrentQueue<RecordedRequest>();

            public RecordingHttpMessageHandler(HttpStatusCode statusCode)
            {
                _statusCode = statusCode;
            }

            public IReadOnlyCollection<RecordedRequest> Requests => _requests.ToArray();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                // Content is read here because HttpClient on .NET Framework disposes it after sending.
                _requests.Enqueue(new RecordedRequest
                {
                    Method = request.Method,
                    Uri = request.RequestUri,
                    ContentType = request.Content?.Headers.ContentType?.ToString(),
                    Content = request.Content == null ? null : await request.Content.ReadAsStringAsync()
                });

                return new HttpResponseMessage(_statusCode);
            }
        }

        private sealed class RecordedRequest
        {
            public HttpMethod Method { get; set; }
            public Uri Uri { get; set; }
            public string ContentType { get; set; }
            public string Content { get; set; }
        }
    }
}
