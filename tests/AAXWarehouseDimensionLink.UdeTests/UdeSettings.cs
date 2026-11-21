using System;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Reads where the environment under test is and how to sign in to it. Everything comes from
    /// environment variables, so no address and no secret is ever written into the repository.
    /// </summary>
    /// <remarks>
    /// Required: <c>AAXWDL_ENVIRONMENT_URL</c>, and either <c>AAXWDL_ACCESS_TOKEN</c> or the three of
    /// <c>AAXWDL_TENANT_ID</c>, <c>AAXWDL_CLIENT_ID</c> and <c>AAXWDL_CLIENT_SECRET</c>. Everything
    /// else has a default that fits the Contoso demonstration data.
    /// </remarks>
    public static class UdeSettings
    {
        /// <summary>The reason shown for every test when the environment is not configured.</summary>
        public const string NotConfiguredReason =
            "Set AAXWDL_ENVIRONMENT_URL and either AAXWDL_ACCESS_TOKEN or AAXWDL_TENANT_ID, " +
            "AAXWDL_CLIENT_ID and AAXWDL_CLIENT_SECRET to run these tests against an environment.";

        /// <summary>The address of the environment, without a trailing slash.</summary>
        public static string EnvironmentUrl => (Read("AAXWDL_ENVIRONMENT_URL") ?? string.Empty).TrimEnd('/');

        /// <summary>A bearer token acquired beforehand; when present no sign-in is attempted.</summary>
        public static string AccessToken => Read("AAXWDL_ACCESS_TOKEN");

        /// <summary>The Microsoft Entra tenant of the application registration.</summary>
        public static string TenantId => Read("AAXWDL_TENANT_ID");

        /// <summary>The application (client) id registered in the environment.</summary>
        public static string ClientId => Read("AAXWDL_CLIENT_ID");

        /// <summary>The client secret of the application registration.</summary>
        public static string ClientSecret => Read("AAXWDL_CLIENT_SECRET");

        /// <summary>The company that has the warehouse dimension link configured.</summary>
        public static string ConfiguredCompany => (Read("AAXWDL_CONFIGURED_COMPANY") ?? "USMF").ToLowerInvariant();

        /// <summary>The company that does not have the warehouse dimension link configured.</summary>
        public static string UnconfiguredCompany => (Read("AAXWDL_UNCONFIGURED_COMPANY") ?? "USSI").ToLowerInvariant();

        /// <summary>
        /// Indicates whether enough is set to reach an environment. The tests are skipped, not failed,
        /// when it is not, so a build without an environment stays green.
        /// </summary>
        public static bool IsConfigured
        {
            get
            {
                if (string.IsNullOrWhiteSpace(EnvironmentUrl))
                {
                    return false;
                }

                bool hasToken = !string.IsNullOrWhiteSpace(AccessToken);
                bool hasClientCredentials =
                    !string.IsNullOrWhiteSpace(TenantId) &&
                    !string.IsNullOrWhiteSpace(ClientId) &&
                    !string.IsNullOrWhiteSpace(ClientSecret);

                return hasToken || hasClientCredentials;
            }
        }

        /// <summary>
        /// Reads an optional override for a piece of master data of a company, such as
        /// <c>AAXWDL_USMF_CUSTOMER</c>.
        /// </summary>
        /// <param name="company">The company.</param>
        /// <param name="what">What is being overridden: CUSTOMER, VENDOR, ITEM, WAREHOUSE_A or WAREHOUSE_B.</param>
        /// <returns>The override, or null when none is set.</returns>
        public static string Override(string company, string what)
        {
            return Read("AAXWDL_" + company.ToUpperInvariant() + "_" + what);
        }

        private static string Read(string name)
        {
            string value = Environment.GetEnvironmentVariable(name);

            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
