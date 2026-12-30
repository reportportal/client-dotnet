using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportPortal.Shared.Extensibility.Embedded.Analytics
{
    /// <summary>
    /// Stores the client identifier in a properties file, by default <c>~/.rp/rp.properties</c>, shared by ReportPortal agents.
    /// </summary>
    internal sealed class ClientIdProvider : IClientIdProvider
    {
        /// <summary>
        /// Default path to the properties file in the user profile folder.
        /// </summary>
        public static readonly string FILE_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rp", "rp.properties");
        private const string CLIENT_ID_KEY = "client.id";
        private readonly string _propertiesFilePath;

        /// <summary>
        /// Creates an instance of ClientIdProvider that reads and writes the client ID in the specified properties file.
        /// </summary>
        /// <param name="propertiesFilePath">Path to the properties file.</param>
        public ClientIdProvider(string propertiesFilePath)
        {
            _propertiesFilePath = propertiesFilePath ?? throw new ArgumentNullException(nameof(propertiesFilePath));
        }

        /// <summary>
        /// Asynchronously gets the client ID from the properties file. 
        /// If the file does not exist or the client ID is not found, a new ID is generated and saved to the file.
        /// </summary>
        /// <returns>The client ID as a string.</returns>
        public async Task<string> GetClientIdAsync()
        {
            string clientId = await ReadClientIdAsync(_propertiesFilePath);

            if (string.IsNullOrEmpty(clientId))
            {
                clientId = Guid.NewGuid().ToString();
                await SaveClientIdAsync(_propertiesFilePath, clientId);
            }

            return clientId;
        }

        private static async Task<string> ReadClientIdAsync(string propertiesFilePath)
        {
            if (File.Exists(propertiesFilePath))
            {
                using (var reader = new StreamReader(propertiesFilePath))
                {
                    var contents = await reader.ReadToEndAsync();
                    var matches = new Regex($@"{CLIENT_ID_KEY}\s*=\s*(\S*)").Matches(contents);
                    if (matches.Count > 0)
                    {
                        return matches[0].Groups[1].Value.Trim();
                    }
                }
            }

            return null;
        }

        private static async Task SaveClientIdAsync(string propertiesFilePath, string clientId)
        {
            StringBuilder contents = new StringBuilder();
            if (File.Exists(propertiesFilePath))
            {
                using (var reader = new StreamReader(propertiesFilePath))
                {
                    contents.Append(await reader.ReadToEndAsync());
                    if (contents.Length > 0 && !contents.ToString().EndsWith("\n"))
                    {
                        contents.Append("\n");
                    }
                }
            }
            contents.Append($"{CLIENT_ID_KEY} = {clientId}\n");

            Directory.CreateDirectory(Path.GetDirectoryName(propertiesFilePath)); // Ensure the directory exists
            using (var writer = new StreamWriter(propertiesFilePath))
            {
                await writer.WriteAsync(contents.ToString());
            }
        }
    }
}
