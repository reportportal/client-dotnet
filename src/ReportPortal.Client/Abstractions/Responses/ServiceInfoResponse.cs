using System.Text.Json.Serialization;

namespace ReportPortal.Client.Abstractions.Responses
{
    /// <summary>
    /// Represents the response from the /api/info endpoint.
    /// </summary>
    public class ServiceInfoResponse
    {
        /// <summary>
        /// Gets or sets the service extensions information.
        /// </summary>
        [JsonPropertyName("extensions")]
        public ServiceInfoExtensions Extensions { get; set; }
    }
}
