using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Tests the two helpers every other test leans on. They need no environment, so they run
    /// everywhere and keep the rest honest: a wrong record address or a careless segment match would
    /// make the environment tests pass or fail for the wrong reason.
    /// </summary>
    public class HelperTests
    {
        [Theory]
        [InlineData("001-11-022", "11", true)]
        [InlineData("11", "11", true)]
        [InlineData("11-022", "11", true)]
        [InlineData("001-022-11", "11", true)]
        [InlineData("001|11|022", "11", true)]
        [InlineData("001-12-801-022", "12-801", true)]
        [InlineData("001-111-022", "11", false)]
        [InlineData("001-A11-022", "11", false)]
        [InlineData("001-11B-022", "11", false)]
        [InlineData("001--022", "11", false)]
        [InlineData("", "11", false)]
        [InlineData("001-11-022", "", false)]
        [InlineData(null, "11", false)]
        public void HasSegment_MatchesWholeSegmentsOnly(string dimensions, string value, bool expected)
        {
            Assert.Equal(expected, UdeFixture.HasSegment(dimensions, value));
        }

        [Fact]
        public void Resource_SingleTextKey_IsQuoted()
        {
            Assert.Equal(
                "SalesOrderHeadersV4(dataAreaId='usmf',SalesOrderNumber='000123')",
                UdeClient.Resource("SalesOrderHeadersV4", ("dataAreaId", "usmf"), ("SalesOrderNumber", "000123")));
        }

        [Fact]
        public void Resource_NumericKey_IsNotQuoted()
        {
            Assert.Equal(
                "PurchaseOrderLinesV2(dataAreaId='usmf',PurchaseOrderNumber='00000042',LineNumber=1)",
                UdeClient.Resource("PurchaseOrderLinesV2", ("dataAreaId", "usmf"), ("PurchaseOrderNumber", "00000042"), ("LineNumber", 1L)));
        }

        [Fact]
        public void Resource_QuoteInKey_IsDoubledAndEscaped()
        {
            Assert.Equal(
                "SalesOrderLines(dataAreaId='usmf',InventoryLotId='A%27%27B%20C')",
                UdeClient.Resource("SalesOrderLines", ("dataAreaId", "usmf"), ("InventoryLotId", "A'B C")));
        }
    }
}
