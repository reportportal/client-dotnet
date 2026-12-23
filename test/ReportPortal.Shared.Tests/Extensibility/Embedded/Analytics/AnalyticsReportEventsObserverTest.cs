using FluentAssertions;
using Moq;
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
using RichardSzalay.MockHttp;
using System;
using System.Diagnostics;
using System.Linq;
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
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                var queryParams = m.RequestUri.Query.TrimStart('?').Split('&')
                .Select(pair => pair.Split(new char[] { '=' }, 2))
                .ToDictionary(pair => HttpUtility.UrlDecode(pair[0]), pair => pair.Length == 2 ? HttpUtility.UrlDecode(pair[1]) : "");
                if (queryParams.Count() == 0)
                {
                    return false;
                }
                var isOk = queryParams.ContainsKey("measurement_id") && queryParams["measurement_id"].StartsWith("G-");
                isOk = isOk && queryParams.ContainsKey("api_secret") && !string.IsNullOrEmpty(queryParams["api_secret"]);
                isOk = isOk && m.Content.Headers.ContentType.ToString().StartsWith("application/json");
                var content = m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                isOk = isOk && content.Contains("\"client_id\":\"");
                isOk = isOk && content.Contains("\"events\":[{\"");
                isOk = isOk && content.Contains("\"params\":{\"");
                return isOk;
            }).Respond(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            mockHttpHandler.VerifyNoOutstandingExpectation();
        }

        [Fact]
        public async Task ShouldIncludeInstanceIdInPayload()
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                if (m.Content == null) return false;
                var content = m.Content.ReadAsStringAsync().ConfigureAwait(false).GetAwaiter().GetResult();
                using (var json = JsonDocument.Parse(content))
                {
                    var events = json.RootElement.GetProperty("events");
                    return events.GetArrayLength() == 1
                        && events[0].GetProperty("name").GetString() == "start_launch"
                        && events[0].GetProperty("params").GetProperty("instanceID").GetString() == "test-instance-uuid"
                        && !events[0].GetProperty("params").TryGetProperty("framework_version", out _);
                }
            }).Respond(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            mockHttpHandler.VerifyNoOutstandingExpectation();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ShouldSendNotSetInstanceIdIfServiceInfoFails(bool serviceError)
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                if (m.Content == null) return false;
                var content = m.Content.ReadAsStringAsync().ConfigureAwait(false).GetAwaiter().GetResult();
                return content.Contains("\"client_name\":\"commons-dotnet\"") && content.Contains("\"instanceID\":\"not_set\"");
            }).Respond(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();
            Exception error = new HttpRequestException("Not found");
            if (serviceError)
            {
                error = new ServiceException("Service error", HttpStatusCode.InternalServerError, new Uri("https://example.test/api/info"), HttpMethod.Get, "response details");
            }
            service.As<IClientServiceWithServiceInfo>().Setup(s => s.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(error);

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            mockHttpHandler.VerifyNoOutstandingExpectation();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public async Task ShouldSendEventWithoutInstanceIdIfInstanceIsAbsent(string instance)
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                if (m.Content == null) return false;
                var content = m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return content.Contains("\"client_name\":\"commons-dotnet\"") && !content.Contains("instanceID");
            }).Respond(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();
            service.As<IClientServiceWithServiceInfo>().Setup(s => s.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceInfoResponse
            {
                Extensions = new ServiceInfoResponse.ServiceInfoExtensions
                {
                    Result = new ServiceInfoResponse.ServiceInfoExtensionsResult { Instance = instance }
                }
            });

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            mockHttpHandler.VerifyNoOutstandingExpectation();
        }

        [Fact]
        public async Task ShouldRequestServiceInfoWithCancellableToken()
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.When(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").Respond(HttpStatusCode.OK);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var service = new MockServiceBuilder().Build();

            new LaunchReporterBuilder(service.Object).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            service.As<IClientServiceWithServiceInfo>().Verify(s => s.ServiceInfo.GetAsync(It.Is<CancellationToken>(t => t.CanBeCanceled)), Times.Once);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ShouldSendNotSetInstanceIdIfClientServiceCannotProvideServiceInfo(bool legacyClientService)
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                var content = m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return content.Contains("\"client_name\":\"commons-dotnet\"") && content.Contains("\"instanceID\":\"not_set\"");
            }).Respond(HttpStatusCode.OK);

            var observer = new AnalyticsReportEventsObserver(mockHttpHandler);
            var source = new Mock<IReportEventsSource>();
            var configuration = new Mock<IConfiguration>();
            configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
            Mock<IClientService> client;
            if (legacyClientService)
            {
                client = new Mock<IClientService>();
            }
            else
            {
                var serviceWithInfo = new Mock<IClientServiceWithServiceInfo>();
                serviceWithInfo.Setup(c => c.ServiceInfo).Returns((IServiceInfoResource)null);
                client = serviceWithInfo.As<IClientService>();
            }
            var reporter = new Mock<ILaunchReporter>();

            observer.Initialize(source.Object);
            source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
            source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));
            await WaitForAnalyticsAsync(observer);

            mockHttpHandler.VerifyNoOutstandingExpectation();
        }

        [Fact]
        public async Task ShouldTrackEveryLaunchAndAwaitAllAnalyticsTasks()
        {
            // create the client id file upfront, concurrent first-time creation is not what this test verifies
            await ClientIdProvider.GetClientIdAsync();

            // the mock handler's expectation queue is not thread-safe, so use a backed definition for concurrent requests
            var mockHttpHandler = new MockHttpMessageHandler();
            var request = mockHttpHandler.When(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").Respond(HttpStatusCode.OK);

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

            mockHttpHandler.GetMatchCount(request).Should().Be(2);
        }

        [Fact]
        public async Task ShouldNotThrow()
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").Respond(HttpStatusCode.InternalServerError);

            var analyticsObserver = new AnalyticsReportEventsObserver(mockHttpHandler);
            var extManager = new Shared.Extensibility.ExtensionManager();
            extManager.ReportEventObservers.Add(analyticsObserver);

            var client = new MockServiceBuilder().Build().Object;
            new LaunchReporterBuilder(client).With(extManager).Build(1, 0, 0).Sync();
            await WaitForAnalyticsAsync(analyticsObserver);

            mockHttpHandler.VerifyNoOutstandingExpectation();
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
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").Respond(HttpStatusCode.InternalServerError);

            AnalyticsReportEventsObserver.DefineConsumer("agent1", "5.0");

            AnalyticsReportEventsObserver.AgentName.Should().Be("agent1");
            AnalyticsReportEventsObserver.AgentVersion.Should().Be("5.0");
        }

        [Fact]
        public void ShouldDefineConsumerWithEmptyAgentName()
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").Respond(HttpStatusCode.InternalServerError);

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
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                sent.TrySetResult(m.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                return true;
            }).Respond(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler) { LaunchFinishWaitTimeout = TimeSpan.FromMilliseconds(300) })
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientServiceWithServiceInfo>();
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
                        Extensions = new ServiceInfoResponse.ServiceInfoExtensions
                        {
                            Result = new ServiceInfoResponse.ServiceInfoExtensionsResult { Instance = "delayed-instance" }
                        }
                    });

                    (await Task.WhenAny(sent.Task, Task.Delay(TimeSpan.FromSeconds(30)))).Should().Be(sent.Task);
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
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                var content = m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return content.Contains("\"instanceID\":\"slow-instance\"");
            }).Respond(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler) { LaunchFinishWaitTimeout = TimeSpan.FromSeconds(30) })
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientServiceWithServiceInfo>();
                client.Setup(c => c.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).Returns(lookupResult.Task);
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);
                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));

                var releaseLookup = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    lookupResult.SetResult(new ServiceInfoResponse
                    {
                        Extensions = new ServiceInfoResponse.ServiceInfoExtensions
                        {
                            Result = new ServiceInfoResponse.ServiceInfoExtensionsResult { Instance = "slow-instance" }
                        }
                    });
                });

                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                // the event must be already delivered once launch finish returns
                mockHttpHandler.VerifyNoOutstandingExpectation();
                await releaseLookup;
            }
        }

        [Fact]
        public void ShouldNotRequestServiceInfoIfAnalyticsIsDisabled()
        {
            var mockHttpHandler = new MockHttpMessageHandler();

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler))
            {
                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(false);
                var client = new Mock<IClientServiceWithServiceInfo>();
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);

                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                client.Verify(c => c.ServiceInfo, Times.Never);
                observer.AnalyticsTask.Should().BeNull();
            }
        }

        [Fact]
        public async Task ShouldDeliverNotSetInstanceIdBeforeLaunchFinishReturnsIfServiceInfoTimesOutWithDefaults()
        {
            var mockHttpHandler = new MockHttpMessageHandler();
            mockHttpHandler.Expect(HttpMethod.Post, "https://www.google-analytics.com/mp/collect").With(m =>
            {
                var content = m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return content.Contains("\"instanceID\":\"not_set\"");
            }).Respond(HttpStatusCode.OK);

            using (var observer = new AnalyticsReportEventsObserver(mockHttpHandler))
            {
                observer.ServiceInfoTimeout.Should().Be(TimeSpan.FromSeconds(3));
                observer.LaunchFinishWaitTimeout.Should().Be(TimeSpan.FromSeconds(5));

                var source = new Mock<IReportEventsSource>();
                var configuration = new Mock<IConfiguration>();
                configuration.Setup(c => c.GetValue("Analytics:Enabled", true)).Returns(true);
                var client = new Mock<IClientServiceWithServiceInfo>();
                client.Setup(c => c.ServiceInfo.GetAsync(It.IsAny<CancellationToken>())).Returns<CancellationToken>(async ct =>
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return new ServiceInfoResponse();
                });
                var reporter = new Mock<ILaunchReporter>();
                observer.Initialize(source.Object);

                source.Raise(s => s.OnBeforeLaunchStarting += null, reporter.Object, new BeforeLaunchStartingEventArgs(client.Object, configuration.Object, null));
                source.Raise(s => s.OnAfterLaunchFinished += null, reporter.Object, new AfterLaunchFinishedEventArgs(client.Object, configuration.Object));

                mockHttpHandler.VerifyNoOutstandingExpectation();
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

        private static async Task WaitForAnalyticsAsync(AnalyticsReportEventsObserver observer)
        {
            var task = observer.AnalyticsTask;
            task.Should().NotBeNull();
            (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)))).Should().Be(task);
            await task;
        }
    }
}
