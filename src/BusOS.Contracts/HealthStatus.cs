namespace BusOS.Contracts;

public sealed record HealthStatus(
    string Status,
    string Service,
    string Environment,
    DateTimeOffset TimestampUtc);
