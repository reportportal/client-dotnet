using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReportPortal.Client.IntegrationTests
{
    public class BaseFixture
    {
        public Service Service { get; }

        public string Username { get; } = "default@reportportal.internal";
        
        public string Password { get; } = "1q2w3e";
        
        public string ProjectName { get; } = "default_reportportal_internal_personal";
        public string ProjectKey { get; } = "my-organization.default-reportportal-internal-personal";

        public BaseFixture()
        {
            var url = "https://demo.reportportal.io";
            //var url = "http://localhost:8080";

            var httpClientHandler = new HttpClientHandler();
            httpClientHandler.ServerCertificateCustomValidationCallback = (a, b, c, d) => true;

            using (var httpClient = new HttpClient(httpClientHandler))
            {
                httpClient.BaseAddress = new Uri(url);

                using (var uiTokenRequestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/sso/oauth/token"))
                {
                    uiTokenRequestMessage.Content = new StringContent($"grant_type=password&username={Username}&password={Password}", Encoding.UTF8, "application/x-www-form-urlencoded");
                    uiTokenRequestMessage.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes("ui:uiman")));

                    using (var uiTokenResponseMessage = httpClient.SendAsync(uiTokenRequestMessage).GetAwaiter().GetResult())
                    {
                        uiTokenResponseMessage.EnsureSuccessStatusCode();

                        var uiTokenJson = uiTokenResponseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                        var uiToken = JsonSerializer.Deserialize<TokenModel>(uiTokenJson);

                        Service = new Service(new Uri($"{url}/api/v1"), ProjectKey, uiToken.AccessToken);
                    }
                }
            }
        }

        class TokenModel
        {
            [JsonPropertyName("access_token")]
            public string AccessToken { get; set; }
        }
    }
}
