using System.Threading.Tasks;

namespace ReportPortal.Shared.Extensibility.Embedded.Analytics
{
    /// <summary>
    /// Provides an anonymous client identifier used for analytics.
    /// </summary>
    public interface IClientIdProvider
    {
        /// <summary>
        /// Gets the client identifier, generating and persisting a new one if it doesn't exist yet.
        /// </summary>
        /// <returns>The client identifier.</returns>
        Task<string> GetClientIdAsync();
    }
}
