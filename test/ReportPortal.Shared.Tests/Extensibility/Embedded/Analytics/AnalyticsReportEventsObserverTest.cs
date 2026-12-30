using FluentAssertions;
using Moq;
using Moq.Protected;
using ReportPortal.Client;
using ReportPortal.Client.Abstractions;
using ReportPortal.Client.Abstractions.Resources;
using ReportPortal.Client.Abstractions.Responses;
using ReportPortal.Shared.Configuration;
using ReportPortal.Shared.Extensibility.Embedded.Analytics;
using ReportPortal.Shared.Extensibility.ReportEvents;
using ReportPortal.Shared.Extensibility.ReportEvents.EventArgs;
using ReportPortal.Shared.Reporter;
using ReportPortal.Shared.Tests.Helpers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace ReportPortal.Shared.Tests.Extensibility.Embedded.Analytics
{
    // shares the client id file with ClientIdProviderTest
    [Collection("Static")]
    public class AnalyticsReportEventsObserverTest
    {
        [Fact]
        public async Task ShouldHaveCorrectFormat()
        {
            var httpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);
            var clientIdProvider = new Mock<IClientIdProvider>();
            clientIdProvider.Setup(p => p.GetClientIdAsync()).ReturnsAsync("test-client-id");
            var analyticsObserver = new AnalyticsReportEventsObserver(httpHandler, clientIdProvider.Object);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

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
        public async Task ShouldIncludeInstanceIdInPayload()
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            var request = AssertAnalyticsRequest(mockHttpHandler);
            using (var json = JsonDocument.Parse(request.Content))
            {
                var events = json.RootElement.GetProperty("events");
                events.GetArrayLength().Should().Be(1);
                events[0].GetProperty("name").GetString().Should().Be("start_launch");
                events[0].GetProperty("params").GetProperty("instanceID").GetString().Should().Be("test-instance-uuid");
                events[0].GetProperty("params").TryGetProperty("framework_version", out _).Should().BeFalse();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ShouldSendNotSetInstanceIdIfServiceInfoFails(bool serviceError)
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();
            Exception error = new HttpRequestException("Not found");
            if (serviceError)
            {
                error = new ServiceException("Service error", HttpStatusCode.InternalServerError, new Uri("https://example.test/api/info"), HttpMethod.Get, "response details");
            }
            service.Setup(s => s.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(error);

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            AssertAnalyticsRequest(mockHttpHandler).Content.Should().Contain("\"client_name\":\"commons-dotnet\"")
                .And.Contain("\"instanceID\":\"not_set\"");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public async Task ShouldSendEventWithoutInstanceIdIfInstanceIsAbsent(string instance)
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();
            service.Setup(s => s.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceInfoResponse
            {
                Extensions = new ServiceInfoExtensions
                {
                    Result = new ServiceInfoExtensionsResult { Instance = instance }
                }
            });

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            AssertAnalyticsRequest(mockHttpHandler).Content.Should().Contain("\"client_name\":\"commons-dotnet\"")
                .And.NotContain("instanceID");
        }

        [Fact]
        public async Task ShouldRequestServiceInfoWithCancellableToken()
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            AssertAnalyticsRequest(mockHttpHandler);
            service.Verify(s => s.ServiceInfo.GetAsync(It.Is<CancellationToken>(t => t.CanBeCanceled)), Times.Once);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ShouldSendNotSetInstanceIdIfClientServiceCannotProvideServiceInfo(bool legacyClientService)
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var observer = new AnalyticsReportEventsObserver(mockHttpHandler);
            var source = new Mock<IReportEventsSource>();
            var configuration = new Mock<IConfiguration>();
            configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
            Mock<IClientService> client;
            client = new Mock<IClientService>();
            if (!legacyClientService)
            {
                client.Setup(c => c.ServiceInfo).Returns((IServiceInfoResource)null);
            }
            var reporter = new Mock<ILaunchReporter>();

            observer.Initialize(source.Object);
            source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
            source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));
            await WaitForAnalyticsAsync(observer);

            AssertAnalyticsRequest(mockHttpHandler).Content.Should().Contain("\"client_name\":\"commons-dotnet\"")
                .And.Contain("\"instanceID\":\"not_set\"");
        }

        [Fact]
        public async Task ShouldTrackEveryLaunchAndAwaitAllAnalyticsTasks()
        {
            // create the client id file upfront, concurrent first-time creation is not what this test verifies
            await new ClientIdProvider(ClientIdProvider.DefaultFilePath).GetClientIdAsync();

            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            var observer = new AnalyticsReportEventsObserver(mockHttpHandler);
            var source = new Mock<IReportEventsSource>();
            var configuration = new Mock<IConfiguration>();
            configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
            var client = new Mock<IClientService>();
            var reporter = new Mock<ILaunchReporter>();

            observer.Initialize(source.Object);
            source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
            source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
            await WaitForAnalyticsAsync(observer);

            mockHttpHandler.Requests.Count.Should().Be(2);
            foreach (var request in mockHttpHandler.Requests)
            {
                AssertAnalyticsRequest(request);
            }
        }

        [Fact]
        public async Task ShouldNotThrow()
        {
            var httpHandler = new RecordingHttpMessageHandler(HttpStatusCode.InternalServerError);
            var clientIdProvider = new Mock<IClientIdProvider>();
            clientIdProvider.Setup(p => p.GetClientIdAsync()).ReturnsAsync("test-client-id");
            var analyticsObserver = new AnalyticsReportEventsObserver(httpHandler, clientIdProvider.Object);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            httpHandler.Requests.Should().ContainSingle();
        }

        [Fact]
        public async Task ShouldHandleBackgroundSetupFailureWithoutAffectingLaunchCompletion()
        {
            using (var observer = new AnalyticsReportEventsObserver())
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                configuration.Setup(c => c.GetValue("Server:IgnoreSslErrors", false)).Throws(new InvalidOperationException("Configuration error"));
                var client = new Mock<IClientService>();
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);

                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
                await WaitForAnalyticsAsync(observer);
                Action finish = () => source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                finish.Should().NotThrow();
            }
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
        public async Task ShouldWaitForPendingServiceInfoOnLaunchFinishOnlyUpToTimeoutAndSendAfterward()
        {
            var lookupStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var lookupResult = new TaskCompletionSource<ServiceInfoResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var sent = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK, request => sent.TrySetResult(request.Content));

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler) { LaunchFinishWaitTimeout = TimeSpan.FromMilliseconds(300) })
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientService>();
                client.Setup(c => c.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).Returns(() =>
                {
                    lookupStarted.TrySetResult(true);
                    return lookupResult.Task;
                });
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);
                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));

                try
                {
                    (await Task.WhenAny(lookupStarted.Task, Task.Delay(TimeSpan.FromSeconds(30)))).Should().Be(lookupStarted.Task);
                    var stopwatch = Stopwatch.StartNew();
                    var finish = Task.Run(() => source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object)));
                    (await Task.WhenAny(finish, Task.Delay(TimeSpan.FromSeconds(30)))).Should().Be(finish);
                    await finish;
                    stopwatch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(250));
                    lookupResult.Task.IsCompleted.Should().BeFalse();
                    sent.Task.IsCompleted.Should().BeFalse();

                    lookupResult.SetResult(new ServiceInfoResponse
                    {
                        Extensions = new ServiceInfoExtensions
                        {
                            Result = new ServiceInfoExtensionsResult { Instance = "delayed-instance" }
                        }
                    });

                    (await Task.WhenAny(sent.Task, Task.Delay(TimeSpan.FromSeconds(30)))).Should().Be(sent.Task);
                    AssertAnalyticsRequest(mockHttpHandler);
                    (await sent.Task).Should().Contain("\"instanceID\":\"delayed-instance\"");
                    await WaitForAnalyticsAsync(observer);
                }
                finally
                {
                    lookupResult.TrySetResult(new ServiceInfoResponse());
                }
            }
        }

        [Fact]
        public async Task ShouldWaitForAnalyticsDeliveryOnLaunchFinish()
        {
            var lookupResult = new TaskCompletionSource<ServiceInfoResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler) { LaunchFinishWaitTimeout = TimeSpan.FromSeconds(30) })
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientService>();
                client.Setup(c => c.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).Returns(lookupResult.Task);
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);
                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));

                var releaseLookup = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    lookupResult.SetResult(new ServiceInfoResponse
                    {
                        Extensions = new ServiceInfoExtensions
                        {
                            Result = new ServiceInfoExtensionsResult { Instance = "slow-instance" }
                        }
                    });
                });

                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                // the event must be already delivered once launch finish returns
                AssertAnalyticsRequest(mockHttpHandler).Content.Should().Contain("\"instanceID\":\"slow-instance\"");
                await releaseLookup;
            }
        }

        [Fact]
        public void ShouldNotRequestServiceInfoIfAnalyticsIsDisabled()
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler))
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(false);
                var client = new Mock<IClientService>();
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);

                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                client.Verify(c => c.ServiceInfo, Times.Never);
                observer.AnalyticsTask.Should().BeNull();
                mockHttpHandler.Requests.Should().BeEmpty();
            }
        }

        [Fact]
        public async Task ShouldDeliverNotSetInstanceIdBeforeLaunchFinishReturnsIfServiceInfoTimesOutWithDefaults()
        {
            var mockHttpHandler = new RecordingHttpMessageHandler(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler))
            {
                observer.ServiceInfoTimeout.Should().Be(TimeSpan.FromSeconds(3));
                observer.LaunchFinishWaitTimeout.Should().Be(TimeSpan.FromSeconds(5));

                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientService>();
                client.Setup(c => c.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).Returns<CancellationToken>(async ct =>
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return new ServiceInfoResponse();
                });
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);

                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                AssertAnalyticsRequest(mockHttpHandler).Content.Should().Contain("\"instanceID\":\"not_set\"");
                observer.AnalyticsTask.IsCompleted.Should().BeTrue();
                await observer.AnalyticsTask;
            }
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

        private static RecordedRequest AssertAnalyticsRequest(RecordingHttpMessageHandler handler)
        {
            var request = handler.Requests.Should().ContainSingle().Which;
            AssertAnalyticsRequest(request);
            return request;
        }

        private static void AssertAnalyticsRequest(RecordedRequest request)
        {
            request.Method.Should().Be(HttpMethod.Post);
            request.Uri.GetLeftPart(UriPartial.Path).Should().Be("https://www.google-analytics.com/mp/collect");
        }

        private sealed class RecordingHttpMessageHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode _statusCode;
            private readonly Action<RecordedRequest> _requestReceived;
            private readonly ConcurrentQueue<RecordedRequest> _requests = new ConcurrentQueue<RecordedRequest>();

            public RecordingHttpMessageHandler(HttpStatusCode statusCode, Action<RecordedRequest> requestReceived = null)
            {
                _statusCode = statusCode;
                _requestReceived = requestReceived;
            }

            public IReadOnlyCollection<RecordedRequest> Requests => _requests.ToArray();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                // Content is read here because HttpClient on .NET Framework disposes it after sending.
                var recordedRequest = new RecordedRequest
                {
                    Method = request.Method,
                    Uri = request.RequestUri,
                    ContentType = request.Content?.Headers.ContentType?.ToString(),
                    Content = request.Content == null ? null : await request.Content.ReadAsStringAsync()
                };
                _requests.Enqueue(recordedRequest);
                _requestReceived?.Invoke(recordedRequest);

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

        private static async Task WaitForAnalyticsAsync(AnalyticsReportEventsObserver observer)
        {
            var task = observer.AnalyticsTask;
            task.Should().NotBeNull();
            (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)))).Should().Be(task);
            await task;
        }
    }
}
