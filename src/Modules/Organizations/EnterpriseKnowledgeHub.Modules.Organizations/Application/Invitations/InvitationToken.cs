using System.Security.Cryptography;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;

internal static class InvitationToken
{
    private const int ByteLength = 32;
    private const int HexLength = ByteLength * 2;

    internal static (string Token, string Hash) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(ByteLength);
        return (Convert.ToHexString(bytes), Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal static bool Matches(string expectedHash, string token)
    {
        if (token.Length != HexLength || expectedHash.Length != HexLength)
        {
            return false;
        }

        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(expectedHash), SHA256.HashData(Convert.FromHexString(token)));
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
