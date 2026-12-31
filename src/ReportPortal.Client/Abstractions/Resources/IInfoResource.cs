using ReportPortal.Client.Abstractions.Responses;
using System.Threading;
using System.Threading.Tasks;

namespace ReportPortal.Client.Abstractions.Resources
{
    /// <summary>
    /// Interface for retrieving information from the /api/info endpoint.
    /// </summary>
    public interface IInfoResource
    {
        /// <summary>
        /// Returns general information about the ReportPortal service.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The /api/info response.</returns>
        Task<InfoResponse> GetAsync(CancellationToken cancellationToken = default);
    }
}
