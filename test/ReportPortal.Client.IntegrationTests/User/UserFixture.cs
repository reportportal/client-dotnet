using ReportPortal.Client.Abstractions.Models;
using System.Threading.Tasks;
using Xunit;

namespace ReportPortal.Client.IntegrationTests.User
{
#pragma warning disable xUnit1000 // test user on demo env doesn't have enough permissions to work with users
    class UserFixture : IClassFixture<BaseFixture>
#pragma warning restore xUnit1000
    {
        private Service Service { get; }
        private string ProjectName { get; }

        public UserFixture(BaseFixture baseFixture)
        {
            Service = baseFixture.Service;
            ProjectName = baseFixture.ProjectName;
        }

        [Fact]
        public async Task GetUserInfo()
        {
            var user = await Service.User.GetAsync();
            // Assert.Equal("Used for Net integration check via CI", user.Fullname);
            //Assert.Equal("tester", user.Fullname);
            //Assert.Equal("default", user.Fullname);
            Assert.NotEmpty(user.Email);

            Assert.NotNull(user.AssignedProjects);
            Assert.NotEmpty(user.AssignedProjects.Keys);

            // Assert.Contains("ci-agents-checks", user.AssignedProjects.Keys);
            Assert.Contains(ProjectName, user.AssignedProjects.Keys);
            //Assert.Equal(ProjectRole.Member, user.AssignedProjects["ci-agents-checks"].ProjectRole);
            Assert.Equal(ProjectRole.ProjectManager, user.AssignedProjects[ProjectName].ProjectRole);
        }
    }
}
