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

        /// <summary>
        /// Represents the "extensions" section of the /api/info response.
        /// </summary>
        public class ServiceInfoExtensions
        {
            /// <summary>
            /// Gets or sets the aggregated extensions result.
            /// </summary>
            [JsonPropertyName("result")]
            public ServiceInfoExtensionsResult Result { get; set; }
        }

        /// <summary>
        /// Represents the "extensions.result" section of the /api/info response.
        /// </summary>
        public class ServiceInfoExtensionsResult
        {
            /// <summary>
            /// Gets or sets the unique identifier of the ReportPortal instance. The server returns it under the flat "server.details.instance" key.
            /// </summary>
            [JsonPropertyName("server.details.instance")]
            public string Instance { get; set; }
        }
    }
}
