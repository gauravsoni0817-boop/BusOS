using BusOS.Contracts;

namespace BusOS.Tests.Contracts;

public sealed class HealthStatusTests
{
    [Fact]
    public void HealthStatus_PreservesReportedStatusAndTimestamp()
    {
        var timestamp = new DateTimeOffset(2026, 12, 11, 18, 50, 43, TimeSpan.FromHours(5.5));

        var status = new HealthStatus("healthy", "BusOS API", "Development", timestamp);

        Assert.Equal("healthy", status.Status);
        Assert.Equal("BusOS API", status.Service);
        Assert.Equal(timestamp, status.TimestampUtc);
    }
}
