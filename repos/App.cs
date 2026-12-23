using Microsoft.Extensions.Configuration;
using Microsoft.Identity.Client;
using System.Net;
using System.Security;

namespace PowerApps.Samples
{
    /// <summary>
    /// Manages authentication and initializing samples using WebAPIService
    /// </summary>
    public class App
    {
        /// <summary>環境変数の接頭辞。例: DATAVERSE_Url、DATAVERSE_UserPrincipalName、DATAVERSE_Password</summary>
        private const string EnvironmentPrefix = "DATAVERSE_";

        // 後に足したものが優先される: 既定値 → appsettings.json (秘密でない設定だけ) → ユーザーシークレット → 環境変数
        private static readonly IConfiguration appSettings = BuildConfiguration();

        //Establishes the MSAL app to manage caching access tokens
        private static readonly IPublicClientApplication app = PublicClientApplicationBuilder.Create(appSettings["ClientId"])
            .WithRedirectUri(appSettings["RedirectUri"])
            .WithAuthority(appSettings["Authority"])
            .Build();

        private static IConfiguration BuildConfiguration()
        {
            const string fileName = "appsettings.json";

            // パスワードを設定ファイルに書くと誤って公開しやすいので、ファイルにあれば止める
            IConfiguration file = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile(fileName, optional: true)
                .Build();
            if (!string.IsNullOrEmpty(file["Password"]))
            {
                throw new InvalidOperationException(
                    $"{fileName} に Password を書かないでください。ユーザーシークレットか環境変数 {EnvironmentPrefix}Password に移し、ファイルから削除してください。");
            }

            IConfiguration settings = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    // Microsoft のサンプルが使う、開発・検証用の公開クライアント。本番では自分のアプリの登録に置き換える
                    ["ClientId"] = "51f81489-12ee-4a9e-aaae-a2591f45987d",
                    ["RedirectUri"] = "http://localhost",
                    ["Authority"] = "https://login.microsoftonline.com/organizations",
                    ["Version"] = "9.2",
                    ["MaxRetries"] = "3",
                    ["TimeoutInSeconds"] = "120",
                    ["CallerObjectId"] = Guid.Empty.ToString(),
                })
                .AddConfiguration(file)
                .AddUserSecrets<App>(optional: true)
                .AddEnvironmentVariables(EnvironmentPrefix)
                .Build();

            if (!Uri.TryCreate(settings["Url"], UriKind.Absolute, out _))
            {
                throw new InvalidOperationException(
                    $"接続先の環境の URL がありません。ユーザーシークレットの Url か、環境変数 {EnvironmentPrefix}Url に設定してください。例: https://yourorg.api.crm7.dynamics.com");
            }
            return settings;
        }

        /// <summary>
        /// Returns a Config to pass to the Service constructor.
        /// </summary>
        /// <returns></returns>
        public static Config InitializeApp()
        {
            //Used to configure the service
            Config config = new()
            {
                Url = appSettings["Url"]!.TrimEnd('/'),
                GetAccessToken = GetToken, //Function defined below to manage getting OAuth token

                //Optional settings that have defaults if not specified:
                MaxRetries = byte.Parse(appSettings["MaxRetries"]), //Default: 2
                TimeoutInSeconds = ushort.Parse(appSettings["TimeoutInSeconds"]), //Default: 120
                Version = appSettings["Version"], //Default 9.2
                CallerObjectId = new Guid(appSettings["CallerObjectId"]), //Default empty Guid
                DisableCookies = false
            };
            return config;



        }

        /// <summary>
        /// Returns an Access token for the app based on the user secrets or environment variables.
        /// パスワードが無ければ、ブラウザーを開いてサインインする
        /// </summary>
        /// <returns>An Access token</returns>
        /// <exception cref="Exception"></exception>
        internal static async Task<string> GetToken()
        {
            List<string> scopes = new() { $"{appSettings["Url"]!.TrimEnd('/')}/user_impersonation" };

            var accounts = await app.GetAccountsAsync();

            AuthenticationResult? result;
            if (accounts.Any())
            {
                result = await app.AcquireTokenSilent(scopes, accounts.FirstOrDefault())
                                  .ExecuteAsync();
            }
            else
            {
                // ユーザー名とパスワードでのサインインは推奨されない (多要素認証では使えない)。無人で動かす検証のときだけ使う。
                // https://learn.microsoft.com/entra/identity-platform/v2-oauth-ropc

                if (!string.IsNullOrEmpty(appSettings["Password"]) && !string.IsNullOrEmpty(appSettings["UserPrincipalName"]))
                {
                    try
                    {
                        SecureString password = new NetworkCredential("", appSettings["Password"]).SecurePassword;

                        result = await app.AcquireTokenByUsernamePassword(scopes.ToArray(), appSettings["UserPrincipalName"], password)
                            .ExecuteAsync();
                    }
                    catch (MsalUiRequiredException)
                    {
                        //Open browser to enter credentials when MFA required
                        result = await app.AcquireTokenInteractive(scopes).ExecuteAsync();

                    }
                }
                else
                {
                    result = await app.AcquireTokenInteractive(scopes).ExecuteAsync();
                }
            }

            if (result != null && !string.IsNullOrEmpty(result.AccessToken))
            {

                return result.AccessToken;
            }
            else
            {
                throw new Exception("Failed to get access token.");
            }
        }

    }
}

