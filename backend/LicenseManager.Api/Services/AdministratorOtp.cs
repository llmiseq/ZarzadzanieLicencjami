using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace LicenseManager.Api.Services;

// Chroni klucze TOTP i sprawdza kody dla kont korzystających z drugiego składnika.
public sealed class AdministratorOtp(IDataProtectionProvider protection)
{
    private readonly IDataProtector protector = protection.CreateProtector("ZL.AdministratorTotp.v1");
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public string CreateProtectedKey() => protector.Protect(Convert.ToHexString(RandomNumberGenerator.GetBytes(20)));

    public string EnrollmentKey(string protectedKey)
    {
        var key = Convert.FromHexString(protector.Unprotect(protectedKey));
        var result = new StringBuilder();
        var bits = 0;
        var buffer = 0;
        foreach (var value in key)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }
        return result.ToString();
    }

    public long? Match(string protectedKey, string code, long lastAccepted, DateTimeOffset now)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return null;
        var key = Convert.FromHexString(protector.Unprotect(protectedKey));
        var currentStep = now.ToUnixTimeSeconds() / 30;
        var supplied = Encoding.ASCII.GetBytes(code);
        Span<byte> counter = stackalloc byte[8];
        foreach (var step in new[] { currentStep, currentStep - 1, currentStep + 1 })
        {
            if (step <= lastAccepted) continue;
            BinaryPrimitives.WriteInt64BigEndian(counter, step);
            var digest = HMACSHA1.HashData(key, counter);
            var offset = digest[^1] & 15;
            var value = (BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(offset, 4)) & int.MaxValue) % 1_000_000;
            var expected = Encoding.ASCII.GetBytes(value.ToString("D6", CultureInfo.InvariantCulture));
            if (CryptographicOperations.FixedTimeEquals(supplied, expected)) return step;
        }
        return null;
    }
}
