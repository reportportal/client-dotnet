using ReportPortal.Client.Abstractions.Resources;
using ReportPortal.Client.Abstractions.Responses;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ReportPortal.Client.Resources
{
    internal sealed class ServiceInfoResource : ServiceBaseResource, IServiceInfoResource
    {
        public ServiceInfoResource(HttpClient httpClient) : base(httpClient, string.Empty)
        {
        }

        public async Task<ServiceInfoResponse> GetAsync(CancellationToken cancellationToken = default)
        {
            return await GetAsJsonAsync<ServiceInfoResponse>("info", cancellationToken).ConfigureAwait(false);
        }
    }
}
