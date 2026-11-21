using System.Threading.Tasks;
using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Tests the warehouse override on order headers created from outside, the way an import or an
    /// integration creates them: positive in the company that has the link configured, negative in
    /// the one that does not.
    /// </summary>
    /// <remarks>
    /// A document created this way takes its dimensions from its customer or vendor, so there is no
    /// "before" to compare with. Each test therefore compares documents that differ in nothing but
    /// their warehouse. The value of the linked dimension is the warehouse id, which is how the model
    /// creates the dimension values of the warehouses.
    /// </remarks>
    [Collection(UdeCollection.Name)]
    public class HeaderOverrideTests
    {
        private readonly UdeFixture fixture;

        public HeaderOverrideTests(UdeFixture fixture)
        {
            this.fixture = fixture;
        }

        // Sales orders, link configured

        [UdeFact]
        public async Task SalesOrder_ConfiguredCompany_WithWarehouse_CarriesTheWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, company.WarehouseA);

            Assert.Equal(company.WarehouseA, order.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(order.Dimensions, company.WarehouseA),
                "Sales order " + order.OrderNumber + " for warehouse " + company.WarehouseA + " carries \"" + order.Dimensions + "\".");
        }

        [UdeFact]
        public async Task SalesOrder_ConfiguredCompany_TwoWarehouses_CarryDifferentDimensions()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord first = await fixture.CreateSalesOrderAsync(company, company.WarehouseA);
            CreatedRecord second = await fixture.CreateSalesOrderAsync(company, company.WarehouseB);

            Assert.NotEqual(first.Dimensions, second.Dimensions);
            Assert.True(
                UdeFixture.HasSegment(second.Dimensions, company.WarehouseB),
                "Sales order " + second.OrderNumber + " for warehouse " + company.WarehouseB + " carries \"" + second.Dimensions + "\".");
            Assert.False(
                UdeFixture.HasSegment(first.Dimensions, company.WarehouseB),
                "Sales order " + first.OrderNumber + " for warehouse " + company.WarehouseA + " carries the dimension of warehouse " + company.WarehouseB + ".");
        }

        [UdeFact]
        public async Task SalesOrder_ConfiguredCompany_WithoutWarehouse_CarriesNoWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreateSalesOrderAsync(company, string.Empty);

            Assert.False(
                UdeFixture.HasSegment(order.Dimensions, company.WarehouseA) || UdeFixture.HasSegment(order.Dimensions, company.WarehouseB),
                "Sales order " + order.OrderNumber + " has warehouse \"" + order.Warehouse + "\" but carries \"" + order.Dimensions + "\".");
        }

        // Sales orders, link not configured

        [UdeFact]
        public async Task SalesOrder_UnconfiguredCompany_WithWarehouse_HasTheDimensionsOfAnOrderWithout()
        {
            CompanyData company = fixture.Unconfigured;

            CreatedRecord withWarehouse = await fixture.CreateSalesOrderAsync(company, company.WarehouseA);
            CreatedRecord withoutWarehouse = await fixture.CreateSalesOrderAsync(company, string.Empty);

            Assert.Equal(company.WarehouseA, withWarehouse.Warehouse);
            Assert.Equal(withoutWarehouse.Dimensions, withWarehouse.Dimensions);
        }

        // Purchase orders, link configured

        [UdeFact]
        public async Task PurchaseOrder_ConfiguredCompany_WithWarehouse_CarriesTheWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);

            Assert.Equal(company.WarehouseA, order.Warehouse);
            Assert.True(
                UdeFixture.HasSegment(order.Dimensions, company.WarehouseA),
                "Purchase order " + order.OrderNumber + " for warehouse " + company.WarehouseA + " carries \"" + order.Dimensions + "\".");
        }

        [UdeFact]
        public async Task PurchaseOrder_ConfiguredCompany_TwoWarehouses_CarryDifferentDimensions()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord first = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);
            CreatedRecord second = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseB);

            Assert.NotEqual(first.Dimensions, second.Dimensions);
            Assert.True(
                UdeFixture.HasSegment(second.Dimensions, company.WarehouseB),
                "Purchase order " + second.OrderNumber + " for warehouse " + company.WarehouseB + " carries \"" + second.Dimensions + "\".");
            Assert.False(
                UdeFixture.HasSegment(first.Dimensions, company.WarehouseB),
                "Purchase order " + first.OrderNumber + " for warehouse " + company.WarehouseA + " carries the dimension of warehouse " + company.WarehouseB + ".");
        }

        [UdeFact]
        public async Task PurchaseOrder_ConfiguredCompany_WithoutWarehouse_CarriesNoWarehouseDimension()
        {
            CompanyData company = fixture.Configured;

            CreatedRecord order = await fixture.CreatePurchaseOrderAsync(company, string.Empty);

            Assert.False(
                UdeFixture.HasSegment(order.Dimensions, company.WarehouseA) || UdeFixture.HasSegment(order.Dimensions, company.WarehouseB),
                "Purchase order " + order.OrderNumber + " has warehouse \"" + order.Warehouse + "\" but carries \"" + order.Dimensions + "\".");
        }

        // Purchase orders, link not configured

        [UdeFact]
        public async Task PurchaseOrder_UnconfiguredCompany_WithWarehouse_HasTheDimensionsOfAnOrderWithout()
        {
            CompanyData company = fixture.Unconfigured;

            CreatedRecord withWarehouse = await fixture.CreatePurchaseOrderAsync(company, company.WarehouseA);
            CreatedRecord withoutWarehouse = await fixture.CreatePurchaseOrderAsync(company, string.Empty);

            Assert.Equal(company.WarehouseA, withWarehouse.Warehouse);
            Assert.Equal(withoutWarehouse.Dimensions, withWarehouse.Dimensions);
        }
    }
}
