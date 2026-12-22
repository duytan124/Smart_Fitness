namespace SmartFitness.Core.Interfaces;

public interface IJwtTokenService
{
    string CreateAccessToken(
        Guid userId,
        string role,
        string? email,
        string? phone,
        string fullName);

    string GenerateRefreshToken();

    string HashToken(string rawToken);
}
