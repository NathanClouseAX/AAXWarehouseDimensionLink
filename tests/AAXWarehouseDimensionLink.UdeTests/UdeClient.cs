using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// A small OData client for the data entities of a Finance and Operations environment. It signs
    /// in once, always works across companies, and turns a failed request into an exception that
    /// carries the message the environment gave.
    /// </summary>
    public sealed class UdeClient : IDisposable
    {
        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        private readonly string environmentUrl;
        private bool signedIn;

        public UdeClient()
        {
            environmentUrl = UdeSettings.EnvironmentUrl;
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        /// <summary>
        /// Reads the records of a company from an entity collection.
        /// </summary>
        /// <param name="collection">The public collection name of the entity.</param>
        /// <param name="company">The company whose records to read.</param>
        /// <param name="select">The fields to return, comma separated.</param>
        /// <param name="filter">An OData filter to add to the company filter; optional.</param>
        /// <param name="orderBy">The field to order by; optional.</param>
        /// <param name="top">The most records to return; zero for no limit.</param>
        /// <returns>The records.</returns>
        public async Task<List<JsonElement>> QueryAsync(string collection, string company, string select, string filter = null, string orderBy = null, int top = 0)
        {
            string fullFilter = "dataAreaId eq '" + Escape(company) + "'";

            if (!string.IsNullOrEmpty(filter))
            {
                fullFilter += " and " + filter;
            }

            StringBuilder url = new StringBuilder(collection);
            url.Append("?cross-company=true");
            url.Append("&$filter=").Append(Uri.EscapeDataString(fullFilter));
            url.Append("&$select=").Append(Uri.EscapeDataString(select));

            if (!string.IsNullOrEmpty(orderBy))
            {
                url.Append("&$orderby=").Append(Uri.EscapeDataString(orderBy));
            }

            if (top > 0)
            {
                url.Append("&$top=").Append(top);
            }

            using (JsonDocument document = await SendAsync(HttpMethod.Get, url.ToString(), null).ConfigureAwait(false))
            {
                List<JsonElement> records = new List<JsonElement>();

                foreach (JsonElement record in document.RootElement.GetProperty("value").EnumerateArray())
                {
                    records.Add(record.Clone());
                }

                return records;
            }
        }

        /// <summary>
        /// Reads one record by its key.
        /// </summary>
        /// <param name="resource">The record, as built by <see cref="Resource"/>.</param>
        /// <returns>The record.</returns>
        public async Task<JsonElement> ReadAsync(string resource)
        {
            using (JsonDocument document = await SendAsync(HttpMethod.Get, resource + "?cross-company=true", null).ConfigureAwait(false))
            {
                return document.RootElement.Clone();
            }
        }

        /// <summary>
        /// Creates a record through an entity collection.
        /// </summary>
        /// <param name="collection">The public collection name of the entity.</param>
        /// <param name="fields">The fields to send, including <c>dataAreaId</c>.</param>
        /// <returns>The record as the environment returned it.</returns>
        public async Task<JsonElement> CreateAsync(string collection, IDictionary<string, object> fields)
        {
            string body = JsonSerializer.Serialize(fields);

            using (JsonDocument document = await SendAsync(HttpMethod.Post, collection + "?cross-company=true", body).ConfigureAwait(false))
            {
                return document.RootElement.Clone();
            }
        }

        /// <summary>
        /// Deletes one record by its key.
        /// </summary>
        /// <param name="resource">The record, as built by <see cref="Resource"/>.</param>
        public async Task DeleteAsync(string resource)
        {
            JsonDocument document = await SendAsync(HttpMethod.Delete, resource + "?cross-company=true", null).ConfigureAwait(false);

            document?.Dispose();
        }

        /// <summary>
        /// Builds the address of one record from its key fields.
        /// </summary>
        /// <param name="collection">The public collection name of the entity.</param>
        /// <param name="keys">The key fields in order, as name and value pairs.</param>
        /// <returns>The address, relative to the data root.</returns>
        public static string Resource(string collection, params (string Name, object Value)[] keys)
        {
            StringBuilder resource = new StringBuilder(collection).Append('(');

            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0)
                {
                    resource.Append(',');
                }

                resource.Append(keys[i].Name).Append('=');

                if (keys[i].Value is string text)
                {
                    resource.Append('\'').Append(Uri.EscapeDataString(Escape(text))).Append('\'');
                }
                else
                {
                    resource.Append(Convert.ToString(keys[i].Value, System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            return resource.Append(')').ToString();
        }

        /// <summary>
        /// Reads a text field of a record, treating a missing or null field as blank.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <param name="field">The field.</param>
        /// <returns>The value, or an empty string.</returns>
        public static string Text(JsonElement record, string field)
        {
            if (record.ValueKind == JsonValueKind.Object &&
                record.TryGetProperty(field, out JsonElement value) &&
                value.ValueKind != JsonValueKind.Null)
            {
                return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
            }

            return string.Empty;
        }

        public void Dispose()
        {
            http.Dispose();
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty).Replace("'", "''");
        }

        private async Task<JsonDocument> SendAsync(HttpMethod method, string relativeUrl, string body)
        {
            await SignInAsync().ConfigureAwait(false);

            using (HttpRequestMessage request = new HttpRequestMessage(method, environmentUrl + "/data/" + relativeUrl))
            {
                if (body != null)
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                }

                using (HttpResponseMessage response = await http.SendAsync(request).ConfigureAwait(false))
                {
                    string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new UdeRequestException(method, relativeUrl, response.StatusCode, content);
                    }

                    return string.IsNullOrWhiteSpace(content) ? null : JsonDocument.Parse(content);
                }
            }
        }

        private async Task SignInAsync()
        {
            if (signedIn)
            {
                return;
            }

            string token = UdeSettings.AccessToken;

            if (string.IsNullOrWhiteSpace(token))
            {
                // The client credentials grant. The scope is the environment itself, which is what the
                // application registration was given access to under System administration.
                Dictionary<string, string> form = new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = UdeSettings.ClientId,
                    ["client_secret"] = UdeSettings.ClientSecret,
                    ["scope"] = environmentUrl + "/.default",
                };

                string tokenUrl = "https://login.microsoftonline.com/" + Uri.EscapeDataString(UdeSettings.TenantId) + "/oauth2/v2.0/token";

                using (HttpResponseMessage response = await http.PostAsync(tokenUrl, new FormUrlEncodedContent(form)).ConfigureAwait(false))
                {
                    string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        // The response names the reason and never contains the secret.
                        throw new InvalidOperationException("Signing in to the environment failed (" + (int)response.StatusCode + "): " + content);
                    }

                    using (JsonDocument document = JsonDocument.Parse(content))
                    {
                        token = document.RootElement.GetProperty("access_token").GetString();
                    }
                }
            }

            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            signedIn = true;
        }
    }

    /// <summary>
    /// A request the environment refused, with the message it gave.
    /// </summary>
    public sealed class UdeRequestException : Exception
    {
        public UdeRequestException(HttpMethod method, string relativeUrl, HttpStatusCode statusCode, string content)
            : base(method + " " + relativeUrl + " failed with " + (int)statusCode + " " + statusCode + ": " + Describe(content))
        {
            StatusCode = statusCode;
        }

        /// <summary>The status the environment answered with.</summary>
        public HttpStatusCode StatusCode { get; }

        private static string Describe(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return "(no message)";
            }

            try
            {
                using (JsonDocument document = JsonDocument.Parse(content))
                {
                    if (document.RootElement.TryGetProperty("error", out JsonElement error))
                    {
                        string message = UdeClient.Text(error, "message");

                        if (error.TryGetProperty("innererror", out JsonElement inner))
                        {
                            string innerMessage = UdeClient.Text(inner, "message");

                            if (innerMessage.Length > 0)
                            {
                                message += " " + innerMessage;
                            }
                        }

                        if (message.Length > 0)
                        {
                            return message;
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Not JSON: fall through to the raw text.
            }

            return content.Length > 1000 ? content.Substring(0, 1000) : content;
        }
    }
}
