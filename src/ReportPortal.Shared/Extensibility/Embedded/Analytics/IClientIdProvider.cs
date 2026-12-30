using System.Threading.Tasks;

namespace ReportPortal.Shared.Extensibility.Embedded.Analytics
{
    internal interface IClientIdProvider
    {
        Task<string> GetClientIdAsync();
    }
}
