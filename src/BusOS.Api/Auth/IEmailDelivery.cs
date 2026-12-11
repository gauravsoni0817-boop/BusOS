namespace BusOS.Api.Auth;

public interface IEmailDelivery
{
    Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken);
}

public sealed class DevelopmentEmailDelivery : IEmailDelivery
{
    private readonly ILogger<DevelopmentEmailDelivery> _logger;

    public DevelopmentEmailDelivery(ILogger<DevelopmentEmailDelivery> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "Development email adapter: email delivery is not operational. Email={Email} Subject={Subject}",
            email,
            subject);
        return Task.CompletedTask;
    }
}
