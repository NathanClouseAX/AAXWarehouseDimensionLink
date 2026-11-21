using System.Threading.Tasks;
using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Tests the warehouse override on order lines created from outside. A line has no warehouse
    /// field of its own; it takes its warehouse from its inventory dimensions, which is a different
    /// path through the model from the one a header takes.
    /// </summary>
    [Collection(UdeCollection.Name)]
    public class LineOverrideTests
    {
        private readonly UdeFixture fixture;

        public LineOverrideTests(UdeFixture fixture)
        {
            this.fixture = fixture;
        }

        // Sales lines, link configured

        [UdeFact]
        public async Task SalesLine_ConfiguredCompany_OnAnOrderForTheSameWarehouse_CarriesTheWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, company.WarehouseA);
            CreatedRecord line = await fixture.AddSalesLineAsync(company, order, company.WarehouseA);

            Assert.Equal(company.WarehouseA, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseA),
                "A line of sales order " + order.OrderNumber + " for warehouse " + company.WarehouseA + " carries \"" + line.Dimensions + "\".");
        }

        [UdeFact]
        public async Task SalesLine_ConfiguredCompany_WithItsOwnWarehouse_CarriesTheDimensionOfThatWarehouse()
        {
            CompanyData company = fixture.Configured;

            // The order has no warehouse, so the line cannot inherit the dimension from it.
            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, string.Empty);
            CreatedRecord line = await fixture.AddSalesLineAsync(company, order, company.WarehouseA);

            Assert.Equal(company.WarehouseA, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseA),
                "A line for warehouse " + company.WarehouseA + " on sales order " + order.OrderNumber +
                ", which has no warehouse, carries \"" + line.Dimensions + "\".");
        }

        [UdeFact]
        public async Task SalesLine_ConfiguredCompany_WarehouseOtherThanTheOrder_CarriesTheDimensionOfItsOwnWarehouse()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, company.WarehouseA);
            CreatedRecord line = await fixture.AddSalesLineAsync(company, order, company.WarehouseB);

            Assert.Equal(company.WarehouseB, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseB),
                "A line for warehouse " + company.WarehouseB + " on sales order " + order.OrderNumber + " for warehouse " +
                company.WarehouseA + " carries \"" + line.Dimensions + "\". Under a locked link such a line cannot be posted.");
        }

        // Sales lines, link not configured

        [UdeFact]
        public async Task SalesLine_UnconfiguredCompany_WithWarehouse_HasTheDimensionsOfALineWithout()
        {
            CompanyData company = fixture.Unconfigured;

            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, string.Empty);
            CreatedRecord withWarehouse = await fixture.AddSalesLineAsync(company, order, company.WarehouseA);
            CreatedRecord withoutWarehouse = await fixture.AddSalesLineAsync(company, order, string.Empty);

            Assert.Equal(company.WarehouseA, withWarehouse.Warehouse);
            Assert.Equal(withoutWarehouse.Dimensions, withWarehouse.Dimensions);
        }

        // Purchase lines, link configured

        [UdeFact]
        public async Task PurchaseLine_ConfiguredCompany_OnAnOrderForTheSameWarehouse_CarriesTheWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);
            CreatedRecord line = await fixture.AddPurchaseLineAsync(company, order, company.WarehouseA);

            Assert.Equal(company.WarehouseA, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseA),
                "A line of purchase order " + order.OrderNumber + " for warehouse " + company.WarehouseA + " carries \"" + line.Dimensions + "\".");
        }

        [UdeFact]
        public async Task PurchaseLine_ConfiguredCompany_WithItsOwnWarehouse_CarriesTheDimensionOfThatWarehouse()
        {
            CompanyData company = fixture.Configured;

            // The order has no warehouse, so the line cannot inherit the dimension from it.
            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, string.Empty);
            CreatedRecord line = await fixture.AddPurchaseLineAsync(company, order, company.WarehouseA);

            Assert.Equal(company.WarehouseA, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseA),
                "A line for warehouse " + company.WarehouseA + " on purchase order " + order.OrderNumber +
                ", which has no warehouse, carries \"" + line.Dimensions + "\".");
        }

        [UdeFact]
        public async Task PurchaseLine_ConfiguredCompany_WarehouseOtherThanTheOrder_CarriesTheDimensionOfItsOwnWarehouse()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);
            CreatedRecord line = await fixture.AddPurchaseLineAsync(company, order, company.WarehouseB);

            Assert.Equal(company.WarehouseB, line.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(line.Dimensions, company.WarehouseB),
                "A line for warehouse " + company.WarehouseB + " on purchase order " + order.OrderNumber + " for warehouse " +
                company.WarehouseA + " carries \"" + line.Dimensions + "\". Under a locked link such a line cannot be posted.");
        }

        // Purchase lines, link not configured

        [UdeFact]
        public async Task PurchaseLine_UnconfiguredCompany_WithWarehouse_HasTheDimensionsOfALineWithout()
        {
            CompanyData company = fixture.Unconfigured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, string.Empty);
            CreatedRecord withWarehouse = await fixture.AddPurchaseLineAsync(company, order, company.WarehouseA);
            CreatedRecord withoutWarehouse = await fixture.AddPurchaseLineAsync(company, order, string.Empty);

            Assert.Equal(company.WarehouseA, withWarehouse.Warehouse);
            Assert.Equal(withoutWarehouse.Dimensions, withWarehouse.Dimensions);
        }
    }
}
