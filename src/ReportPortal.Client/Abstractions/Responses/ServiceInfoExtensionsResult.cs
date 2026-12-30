using System.Text.Json.Serialization;

namespace ReportPortal.Client.Abstractions.Responses
{
    /// <summary>
    /// Represents the "extensions.result" section of the /api/info response.
    /// </summary>
    public class ServiceInfoExtensionsResult
    {
        /// <summary>
        /// Gets or sets the unique identifier of the ReportPortal instance. The server returns it under the flat "server.details.instance" key.
        /// </summary>
        [JsonPropertyName("server.details.instance")]
        public string ServerDetailsInstance { get; set; }
    }
}
