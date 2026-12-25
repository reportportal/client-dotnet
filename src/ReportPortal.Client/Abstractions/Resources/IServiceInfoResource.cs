using ReportPortal.Client.Abstractions.Responses;
using System.Threading;
using System.Threading.Tasks;

namespace ReportPortal.Client.Abstractions.Resources
{
    /// <summary>
    /// Interface for retrieving general service information.
    /// </summary>
    public interface IServiceInfoResource
    {
        /// <summary>
        /// Returns general information about the ReportPortal service.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Service info response.</returns>
        Task<ServiceInfoResponse> GetAsync(CancellationToken cancellationToken = default);
    }
}
