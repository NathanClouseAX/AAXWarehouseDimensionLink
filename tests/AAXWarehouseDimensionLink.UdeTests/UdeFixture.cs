using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// The master data of one company that the tests create documents with.
    /// </summary>
    public sealed class CompanyData
    {
        public string Company { get; set; }
        public string Site { get; set; }
        public string WarehouseA { get; set; }

        /// <summary>A second warehouse in the same site; blank in a company with a single warehouse.</summary>
        public string WarehouseB { get; set; }

        public string Customer { get; set; }
        public string Vendor { get; set; }
        public string Item { get; set; }
    }

    /// <summary>
    /// A document or a line as the environment holds it after it was created.
    /// </summary>
    public sealed class CreatedRecord
    {
        /// <summary>The order number the record belongs to.</summary>
        public string OrderNumber { get; set; }

        /// <summary>The address of the record, for reading it again and for cleaning it up.</summary>
        public string Resource { get; set; }

        /// <summary>The warehouse the record ended up with.</summary>
        public string Warehouse { get; set; }

        /// <summary>The financial dimensions the record ended up with, as the entity displays them.</summary>
        public string Dimensions { get; set; }
    }

    /// <summary>
    /// Shared by every test: one sign-in, the master data of both companies, and the list of what was
    /// created so that it can be deleted again.
    /// </summary>
    /// <remarks>
    /// Unlike the X++ tests, which run in a transaction that is rolled back, these tests really create
    /// orders in the environment. Every order is deleted when the run ends, and none is ever posted.
    /// </remarks>
    public sealed class UdeFixture : IAsyncLifetime
    {
        private readonly List<string> created = new List<string>();

        public UdeClient Client { get; private set; }

        /// <summary>The company that has the warehouse dimension link configured.</summary>
        public CompanyData Configured { get; private set; }

        /// <summary>The company that does not have the warehouse dimension link configured.</summary>
        public CompanyData Unconfigured { get; private set; }

        public async Task InitializeAsync()
        {
            if (!UdeSettings.IsConfigured)
            {
                return;
            }

            Client = new UdeClient();
            Configured = await LoadCompanyAsync(UdeSettings.ConfiguredCompany).ConfigureAwait(false);
            Unconfigured = await LoadCompanyAsync(UdeSettings.UnconfiguredCompany).ConfigureAwait(false);
        }

        public async Task DisposeAsync()
        {
            if (Client == null)
            {
                return;
            }

            // Newest first, so a line never outlives the order it was created on.
            for (int i = created.Count - 1; i >= 0; i--)
            {
                try
                {
                    await Client.DeleteAsync(created[i]).ConfigureAwait(false);
                }
                catch (UdeRequestException)
                {
                    // Deleting an order also deletes its lines, and a failed test may have left
                    // nothing behind. Cleaning up must not turn a passed run into a failed one.
                }
            }

            Client.Dispose();
        }

        /// <summary>
        /// Creates a sales order through the sales order header entity.
        /// </summary>
        /// <param name="company">The company to create it in.</param>
        /// <param name="warehouse">The shipping warehouse; blank for none.</param>
        /// <returns>The order as the environment holds it.</returns>
        public async Task<CreatedRecord> CreateSalesOrderAsync(CompanyData company, string warehouse)
        {
            Dictionary<string, object> fields = new Dictionary<string, object>
            {
                ["dataAreaId"] = company.Company,
                ["OrderingCustomerAccountNumber"] = company.Customer,
                ["DefaultShippingSiteId"] = company.Site,
                ["DefaultShippingWarehouseId"] = warehouse ?? string.Empty,
            };

            JsonElement response = await Client.CreateAsync("SalesOrderHeadersV4", fields).ConfigureAwait(false);
            string number = UdeClient.Text(response, "SalesOrderNumber");
            string resource = UdeClient.Resource("SalesOrderHeadersV4", ("dataAreaId", company.Company), ("SalesOrderNumber", number));

            created.Add(resource);

            return await ReadAsync(resource, number, "DefaultShippingWarehouseId").ConfigureAwait(false);
        }

        /// <summary>
        /// Adds a line to a sales order through the sales order line entity.
        /// </summary>
        /// <param name="company">The company of the order.</param>
        /// <param name="order">The order.</param>
        /// <param name="warehouse">The shipping warehouse of the line; blank for none.</param>
        /// <returns>The line as the environment holds it.</returns>
        public async Task<CreatedRecord> AddSalesLineAsync(CompanyData company, CreatedRecord order, string warehouse)
        {
            Dictionary<string, object> fields = new Dictionary<string, object>
            {
                ["dataAreaId"] = company.Company,
                ["SalesOrderNumber"] = order.OrderNumber,
                ["ItemNumber"] = company.Item,
                ["OrderedSalesQuantity"] = 1,
                ["ShippingSiteId"] = company.Site,
                ["ShippingWarehouseId"] = warehouse ?? string.Empty,
            };

            JsonElement response = await Client.CreateAsync("SalesOrderLines", fields).ConfigureAwait(false);
            string lotId = UdeClient.Text(response, "InventoryLotId");
            string resource = UdeClient.Resource("SalesOrderLines", ("dataAreaId", company.Company), ("InventoryLotId", lotId));

            return await ReadAsync(resource, order.OrderNumber, "ShippingWarehouseId").ConfigureAwait(false);
        }

        /// <summary>
        /// Creates a purchase order through the purchase order header entity.
        /// </summary>
        /// <param name="company">The company to create it in.</param>
        /// <param name="warehouse">The receiving warehouse; blank for none.</param>
        /// <returns>The order as the environment holds it.</returns>
        public async Task<CreatedRecord> CreatePurchaseOrderAsync(CompanyData company, string warehouse)
        {
            Dictionary<string, object> fields = new Dictionary<string, object>
            {
                ["dataAreaId"] = company.Company,
                ["OrderVendorAccountNumber"] = company.Vendor,
                ["DefaultReceivingSiteId"] = company.Site,
                ["DefaultReceivingWarehouseId"] = warehouse ?? string.Empty,
            };

            JsonElement response = await Client.CreateAsync("PurchaseOrderHeadersV2", fields).ConfigureAwait(false);
            string number = UdeClient.Text(response, "PurchaseOrderNumber");
            string resource = UdeClient.Resource("PurchaseOrderHeadersV2", ("dataAreaId", company.Company), ("PurchaseOrderNumber", number));

            created.Add(resource);

            return await ReadAsync(resource, number, "DefaultReceivingWarehouseId").ConfigureAwait(false);
        }

        /// <summary>
        /// Adds a line to a purchase order through the purchase order line entity.
        /// </summary>
        /// <param name="company">The company of the order.</param>
        /// <param name="order">The order.</param>
        /// <param name="warehouse">The receiving warehouse of the line; blank for none.</param>
        /// <returns>The line as the environment holds it.</returns>
        public async Task<CreatedRecord> AddPurchaseLineAsync(CompanyData company, CreatedRecord order, string warehouse)
        {
            Dictionary<string, object> fields = new Dictionary<string, object>
            {
                ["dataAreaId"] = company.Company,
                ["PurchaseOrderNumber"] = order.OrderNumber,
                ["ItemNumber"] = company.Item,
                ["OrderedPurchaseQuantity"] = 1,
                ["ReceivingSiteId"] = company.Site,
                ["ReceivingWarehouseId"] = warehouse ?? string.Empty,
            };

            JsonElement response = await Client.CreateAsync("PurchaseOrderLinesV2", fields).ConfigureAwait(false);
            long lineNumber = response.GetProperty("LineNumber").GetInt64();
            string resource = UdeClient.Resource(
                "PurchaseOrderLinesV2",
                ("dataAreaId", company.Company),
                ("PurchaseOrderNumber", order.OrderNumber),
                ("LineNumber", lineNumber));

            return await ReadAsync(resource, order.OrderNumber, "ReceivingWarehouseId").ConfigureAwait(false);
        }

        /// <summary>
        /// Indicates whether a dimension display value carries a value as one of its segments.
        /// </summary>
        /// <param name="dimensions">The dimensions as the entity displays them.</param>
        /// <param name="value">The value to look for.</param>
        /// <returns>true when the value is a whole segment; otherwise, false.</returns>
        /// <remarks>
        /// The segment delimiter is a setting of the environment, so the value is matched as a whole
        /// word between any two delimiters rather than by splitting on one.
        /// </remarks>
        public static bool HasSegment(string dimensions, string value)
        {
            if (string.IsNullOrEmpty(dimensions) || string.IsNullOrEmpty(value))
            {
                return false;
            }

            return Regex.IsMatch(dimensions, "(^|[^A-Za-z0-9])" + Regex.Escape(value) + "([^A-Za-z0-9]|$)");
        }

        private async Task<CreatedRecord> ReadAsync(string resource, string orderNumber, string warehouseField)
        {
            // Read back rather than trusting the response to the create: the dimensions are what the
            // record holds once every default has run.
            JsonElement record = await Client.ReadAsync(resource).ConfigureAwait(false);

            return new CreatedRecord
            {
                OrderNumber = orderNumber,
                Resource = resource,
                Warehouse = UdeClient.Text(record, warehouseField),
                Dimensions = UdeClient.Text(record, "DefaultLedgerDimensionDisplayValue"),
            };
        }

        private async Task<CompanyData> LoadCompanyAsync(string company)
        {
            CompanyData data = new CompanyData { Company = company };

            await LoadWarehousesAsync(data).ConfigureAwait(false);

            data.Customer = UdeSettings.Override(company, "CUSTOMER")
                ?? await FirstAsync("CustomersV3", company, "CustomerAccount", company == "usmf" ? "US-001" : null).ConfigureAwait(false);

            data.Vendor = UdeSettings.Override(company, "VENDOR")
                ?? await FirstAsync("VendorsV2", company, "VendorAccountNumber", null).ConfigureAwait(false);

            data.Item = UdeSettings.Override(company, "ITEM")
                ?? await FirstItemAsync(company).ConfigureAwait(false);

            return data;
        }

        private async Task LoadWarehousesAsync(CompanyData data)
        {
            List<JsonElement> warehouses = await Client.QueryAsync(
                "Warehouses",
                data.Company,
                "WarehouseId,OperationalSiteId,WarehouseType,AreAdvancedWarehouseManagementProcessesEnabled").ConfigureAwait(false);

            // The same choice the X++ tests make: standard warehouses that do not use the advanced
            // warehouse processes, in warehouse order.
            List<JsonElement> usable = warehouses
                .Where(w => UdeClient.Text(w, "OperationalSiteId").Length > 0)
                .Where(w => UdeClient.Text(w, "WarehouseType") == "Standard" || UdeClient.Text(w, "WarehouseType").Length == 0)
                .Where(w => UdeClient.Text(w, "AreAdvancedWarehouseManagementProcessesEnabled") != "Yes")
                .OrderBy(w => UdeClient.Text(w, "WarehouseId"), StringComparer.Ordinal)
                .ToList();

            string warehouseA = UdeSettings.Override(data.Company, "WAREHOUSE_A");
            string warehouseB = UdeSettings.Override(data.Company, "WAREHOUSE_B");

            JsonElement first = warehouseA == null
                ? usable.FirstOrDefault()
                : warehouses.FirstOrDefault(w => string.Equals(UdeClient.Text(w, "WarehouseId"), warehouseA, StringComparison.OrdinalIgnoreCase));

            Assert.True(first.ValueKind == JsonValueKind.Object, "Company " + data.Company + " has no usable warehouse.");

            data.WarehouseA = UdeClient.Text(first, "WarehouseId");
            data.Site = UdeClient.Text(first, "OperationalSiteId");

            if (warehouseB != null)
            {
                data.WarehouseB = warehouseB;
            }
            else
            {
                JsonElement second = usable.FirstOrDefault(w =>
                    UdeClient.Text(w, "OperationalSiteId") == data.Site &&
                    UdeClient.Text(w, "WarehouseId") != data.WarehouseA);

                data.WarehouseB = second.ValueKind == JsonValueKind.Object ? UdeClient.Text(second, "WarehouseId") : string.Empty;
            }
        }

        private async Task<string> FirstAsync(string collection, string company, string field, string preferred)
        {
            if (preferred != null)
            {
                List<JsonElement> match = await Client.QueryAsync(collection, company, field, field + " eq '" + preferred + "'", null, 1).ConfigureAwait(false);

                if (match.Count > 0)
                {
                    return preferred;
                }
            }

            List<JsonElement> records = await Client.QueryAsync(collection, company, field, null, field, 1).ConfigureAwait(false);

            Assert.True(records.Count > 0, "Company " + company + " has no record in " + collection + ".");

            return UdeClient.Text(records[0], field);
        }

        private async Task<string> FirstItemAsync(string company)
        {
            List<JsonElement> products = await Client.QueryAsync("ReleasedProductsV2", company, "ItemNumber,ProductType", null, "ItemNumber", 50).ConfigureAwait(false);

            JsonElement item = products.FirstOrDefault(p => UdeClient.Text(p, "ProductType") == "Item");

            Assert.True(item.ValueKind == JsonValueKind.Object, "Company " + company + " has no released product that is an item.");

            return UdeClient.Text(item, "ItemNumber");
        }
    }

    /// <summary>
    /// Puts every test in one collection: they share the sign-in and the cleanup, and run one after
    /// the other so two tests never create numbers in the same sequence at once.
    /// </summary>
    [CollectionDefinition(Name)]
    public sealed class UdeCollection : ICollectionFixture<UdeFixture>
    {
        public const string Name = "Environment";
    }
}
