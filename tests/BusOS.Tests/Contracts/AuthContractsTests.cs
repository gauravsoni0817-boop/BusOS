using BusOS.Contracts;

namespace BusOS.Tests.Contracts;

public sealed class AuthContractsTests
{
    [Fact]
    public void RegisterRequest_PreservesNormalizedInputValues()
    {
        var request = new RegisterRequest("Passenger One", "passenger@example.com", "Secure-Password-123!");

        Assert.Equal("Passenger One", request.DisplayName);
        Assert.Equal("passenger@example.com", request.Email);
        Assert.False(string.IsNullOrWhiteSpace(request.Password));
    }

    [Fact]
    public void AuthResponse_ContainsBothTokenTypesAndExpiry()
    {
        var now = DateTimeOffset.UtcNow;
        var response = new AuthResponse(
            "access-token",
            "refresh-token",
            now.AddMinutes(15),
            now.AddDays(14));

        Assert.NotEmpty(response.AccessToken);
        Assert.NotEmpty(response.RefreshToken);
        Assert.True(response.RefreshTokenExpiresUtc > response.AccessTokenExpiresUtc);
    }
}
