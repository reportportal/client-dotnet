using FluentAssertions;
using ReportPortal.Client.Abstractions.Filtering;
using ReportPortal.Client.Abstractions.Models;
using ReportPortal.Client.Abstractions.Requests;
using ReportPortal.Client.Abstractions.Responses;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ReportPortal.Client.Converters;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.LogItem
{
    public class LogItemFixture : IClassFixture<LogItemFixtureBase>, IClassFixture<BaseFixture>
    {
        private readonly LogItemFixtureBase _fixture;

        Service Service { get; }

        public LogItemFixture(LogItemFixtureBase fixture, BaseFixture baseFixture)
        {
            _fixture = fixture;
            Service = baseFixture.Service;
        }

        [Theory]
        [InlineData(LogLevel.Debug)]
        [InlineData(LogLevel.Error)]
        [InlineData(LogLevel.Fatal)]
        [InlineData(LogLevel.Info)]
        [InlineData(LogLevel.Trace)]
        [InlineData(LogLevel.Warning)]
        public async Task CreateLogWithAllLevels(LogLevel level)
        {
            var now = DateTime.UtcNow;
            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = "Log1",
                Time = now,
                Level = level
            });
            Assert.NotNull(log.Uuid);
            var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            Assert.Equal(0, getLog.LaunchId);
            Assert.Equal(_fixture.TestId, getLog.TestItemId);
            Assert.Equal("Log1", getLog.Text);
            Assert.Equal(now.ToString(CultureInfo.InvariantCulture), getLog.Time.ToString(CultureInfo.InvariantCulture));
        }

        [Fact]
        public async Task CreateLogWithAttach()
        {
            var data = new byte[] { 1, 2, 3 };
            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = "Log1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info,
                Attach = new LogItemAttach("application/octet-stream", data)
            });
            Assert.NotNull(log.Uuid);

            // binary is async on server side
            Thread.Sleep(500);

            var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            Assert.Equal("Log1", getLog.Text);

            var logMessage = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            var binaryId = logMessage.Content.Id;
            var logData = await Service.LogItem.GetBinaryDataAsync(binaryId);
            Assert.Equal(data, logData);
        }

        [Fact]
        public async Task CreateLogWithJsonAttach()
        {
            var data = Encoding.Default.GetBytes("{\"a\" = true }");
            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = "Log1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info,
                Attach = new LogItemAttach("application/json", data)
            });
            Assert.NotNull(log.Uuid);

            // binary is async on server side
            Thread.Sleep(500);

            var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            Assert.Equal("Log1", getLog.Text);

            var binaryId = getLog.Content.Id;

            var logData = await Service.LogItem.GetBinaryDataAsync(binaryId);
            Assert.Equal(data, logData);
        }

        [Fact]
        public async Task CreateSeveralLogsWithAttach()
        {
            var requests = new List<CreateLogItemRequest>();

            for (int i = 0; i < 10; i++)
            {
                requests.Add(new CreateLogItemRequest
                {
                    TestItemUuid = _fixture.TestUuid,
                    Text = $"Log{i}",
                    Time = DateTime.UtcNow,
                    Level = LogLevel.Info,
                    Attach = new LogItemAttach("application/json", new byte[] { (byte)i })
                });
            }

            var logs = await Service.LogItem.CreateAsync(requests.ToArray());

            logs.LogItems.Should().HaveCount(10);

            // binary is async on server side
            Thread.Sleep(500);

            for (int i = 0; i < 10; i++)
            {
                var log = logs.LogItems[i];
                log.Uuid.Should().NotBeNullOrEmpty();

                var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);
                Assert.Equal($"Log{i}", getLog.Text);

                var binaryId = getLog.Content.Id;
                var logData = await Service.LogItem.GetBinaryDataAsync(binaryId);
                logData.Should().BeEquivalentTo(new byte[] { (byte)i });
            }
        }

        [Fact]
        public async Task CreateLogForLaunch()
        {
            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                LaunchUuid = _fixture.LaunchUuid,
                Text = "LaunchLog1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info
            });

            var getLog = await GetLaunchLogAsync(_fixture.LaunchId, log.Uuid);

            Assert.Equal(_fixture.LaunchId, getLog.LaunchId);
            Assert.Equal(0, getLog.TestItemId);
        }

        [Fact]
        public async Task CreateLogWithDefaultStartTime()
        {
            var beforeRequest = DateTime.UtcNow;
            var request = new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = "TestLog",
                Level = LogLevel.Info
            };
            var afterRequest = DateTime.UtcNow;

            request.Time.Should().BeOnOrAfter(beforeRequest);
            request.Time.Should().BeOnOrBefore(afterRequest);

            var log = await Service.LogItem.CreateAsync(request);
            var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);

            getLog.Time.Should().BeCloseTo(request.Time, precision: TimeSpan.FromMilliseconds(1));
        }

        [Fact]
        public async Task DeleteLogItem()
        {
            var newTestUuid = (await Service.TestItem.StartAsync(new StartTestItemRequest
            {
                LaunchUuid = _fixture.LaunchUuid,
                Name = "Test2",
                StartTime = DateTime.UtcNow,
                Type = TestItemType.Test
            })).Uuid;

            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = newTestUuid,
                Text = "Log1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info
            });
            Assert.NotNull(log.Uuid);

            await Service.TestItem.FinishAsync(newTestUuid, new FinishTestItemRequest
            {
                EndTime = DateTime.UtcNow,
                Status = Status.Passed

            });

            var tempTest = await Service.TestItem.GetAsync(newTestUuid);
            var tempLogItem = await GetItemLogAsync(tempTest.Id, log.Uuid);

            var message = (await Service.LogItem.DeleteAsync(tempLogItem.Id)).Info;
            Assert.Contains("successfully", message);
        }

        [Fact]
        public async Task GetLogItem()
        {
            var addLogItemRequest = new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = "Log1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info
            };

            var log = await Service.LogItem.CreateAsync(addLogItemRequest);
            Assert.NotNull(log.Uuid);

            var gotLogItem = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            Assert.Equal(addLogItemRequest.Text, gotLogItem.Text);
            Assert.Equal(addLogItemRequest.Level, gotLogItem.Level);
            Assert.Equal("INFO", gotLogItem.LevelString);
            gotLogItem.Time.Should().BeCloseTo(addLogItemRequest.Time, precision: TimeSpan.FromMilliseconds(1));
        }

        [Fact]
        public async Task GetLogItems()
        {
            var newTestUuid = (await Service.TestItem.StartAsync(new StartTestItemRequest
            {
                LaunchUuid = _fixture.LaunchUuid,
                Name = "Test3",
                StartTime = DateTime.UtcNow,
                Type = TestItemType.Test
            })).Uuid;

            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = newTestUuid,
                Text = "Log1",
                Time = DateTime.UtcNow,
                Level = LogLevel.Info
            });
            Assert.NotNull(log.Uuid);

            await Service.TestItem.FinishAsync(newTestUuid, new FinishTestItemRequest
            {
                EndTime = DateTime.UtcNow,
                Status = Status.Passed
            });

            var tempTest = await Service.TestItem.GetAsync(newTestUuid);
            var gotlogs = (await Service.LogItem.GetAsync(new FilterOption
            {
                Filters = new List<Filter>
                        {
                            new Filter(FilterOperation.Equals, "item", tempTest.Id)
                        }
            })).Items;
            Assert.True(gotlogs.Count() > 0);

            var tempLogItem = await GetItemLogAsync(tempTest.Id, log.Uuid);
            var message = (await Service.LogItem.DeleteAsync(tempLogItem.Id)).Info;
            Assert.Contains("successfully", message);
        }

        [Fact]
        public async Task CreateLogWithCustomLevel()
        {
            const string customLevel = "DEBUG";
            const string logText = "Custom Log";
            var now = DateTime.UtcNow;
            var log = await Service.LogItem.CreateAsync(new CreateLogItemRequest
            {
                TestItemUuid = _fixture.TestUuid,
                Text = logText,
                Time = now,
                LevelString = customLevel
            });

            Assert.NotNull(log.Uuid);
            var getLog = await GetItemLogAsync(_fixture.TestId, log.Uuid);
            Assert.Equal(0, getLog.LaunchId);
            Assert.Equal(_fixture.TestId, getLog.TestItemId);
            Assert.Equal(logText, getLog.Text);
            Assert.Equal(customLevel, getLog.LevelString); 
            Assert.Equal(now.ToString(CultureInfo.InvariantCulture), getLog.Time.ToString(CultureInfo.InvariantCulture));
        }

        private Task<LogItemResponse> GetItemLogAsync(long testItemId, string logUuid)
        {
            return FindLogAsync(new Filter(FilterOperation.Equals, "item", testItemId), logUuid);
        }

        private Task<LogItemResponse> GetLaunchLogAsync(long launchId, string logUuid)
        {
            return FindLogAsync(new Filter(FilterOperation.Equals, "launch", launchId), logUuid);
        }

        private async Task<LogItemResponse> FindLogAsync(Filter filter, string logUuid)
        {
            var logs = await Service.LogItem.GetAsync(new FilterOption
            {
                Paging = new Paging(1, 100),
                Sorting = new Sorting(new List<string> { "logTime" }, SortDirection.Descending),
                Filters = new List<Filter> { filter }
            });

            // The list does not return UUIDs, so read each log item by its numeric ID.
            foreach (var item in logs.Items)
            {
                var log = await Service.LogItem.GetAsync(item.Id);

                if (log.Uuid == logUuid)
                {
                    return log;
                }
            }

            throw new InvalidOperationException($"Log item with UUID '{logUuid}' is not found.");
        }
    }
}
