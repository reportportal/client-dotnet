using System.Text.Json.Serialization;

namespace ReportPortal.Client.Abstractions.Responses
{
    /// <summary>
    /// Represents the "extensions" section of the /api/info response.
    /// </summary>
    public class InfoExtensions
    {
        /// <summary>
        /// Gets or sets the aggregated extensions result.
        /// </summary>
        [JsonPropertyName("result")]
        public InfoExtensionsResult Result { get; set; }
    }
}
