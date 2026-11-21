using System.Threading.Tasks;
using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Tests that the environment has what the other tests stand on. When one of these fails, read it
    /// first: the override tests will fail for the same reason, less clearly.
    /// </summary>
    [Collection(UdeCollection.Name)]
    public class EnvironmentTests
    {
        private readonly UdeFixture fixture;

        public EnvironmentTests(UdeFixture fixture)
        {
            this.fixture = fixture;
        }

        [UdeFact]
        public void ConfiguredCompany_HasTwoWarehousesInOneSite()
        {
            CompanyData company = fixture.Configured;

            Assert.False(string.IsNullOrEmpty(company.WarehouseA), "The configured company needs a standard warehouse.");
            Assert.False(
                string.IsNullOrEmpty(company.WarehouseB),
                "The configured company needs a second standard warehouse in site " + company.Site +
                ", so that a test can tell the dimension of one warehouse from that of another.");
            Assert.NotEqual(company.WarehouseA, company.WarehouseB);
        }

        [UdeFact]
        public void UnconfiguredCompany_HasAWarehouse()
        {
            Assert.False(string.IsNullOrEmpty(fixture.Unconfigured.WarehouseA), "The unconfigured company needs a standard warehouse.");
        }

        [UdeFact]
        public void BothCompanies_HaveACustomerAVendorAndAnItem()
        {
            foreach (CompanyData company in new[] { fixture.Configured, fixture.Unconfigured })
            {
                Assert.False(string.IsNullOrEmpty(company.Customer), "Company " + company.Company + " needs a customer.");
                Assert.False(string.IsNullOrEmpty(company.Vendor), "Company " + company.Company + " needs a vendor.");
                Assert.False(string.IsNullOrEmpty(company.Item), "Company " + company.Company + " needs an item.");
            }
        }

        /// <summary>
        /// The override tests read the dimensions of a document from the display value its entity
        /// returns. That value only shows the dimensions that are part of the default dimension
        /// format for integrating applications, so the warehouse dimension has to be in that format.
        /// </summary>
        [UdeFact]
        public async Task ConfiguredCompany_DimensionFormatShowsTheWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);

            Assert.True(
                UdeFixture.HasSegment(order.Dimensions, company.WarehouseA),
                "A purchase order for warehouse " + company.WarehouseA + " shows the dimensions \"" + order.Dimensions +
                "\", which do not include the warehouse. Either company " + company.Company +
                " does not have the warehouse dimension link configured, or the warehouse dimension is missing from " +
                "the default dimension format under General ledger > Chart of accounts > Dimensions > " +
                "Financial dimension configuration for integrating applications.");
        }
    }
}
