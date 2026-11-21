using Xunit;

namespace AAXWarehouseDimensionLink.UdeTests
{
    /// <summary>
    /// Marks a test that needs a deployed environment. Without one the test is reported as skipped
    /// with the reason, instead of failing on a connection it was never given.
    /// </summary>
    public sealed class UdeFactAttribute : FactAttribute
    {
        public UdeFactAttribute()
        {
            if (!UdeSettings.IsConfigured)
            {
                Skip = UdeSettings.NotConfiguredReason;
            }
        }
    }
}
