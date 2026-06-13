using System.Security.Cryptography;
using System.Text;

namespace AutoTinyClone.Audit;

public static class EvidenceRecordHasher
{
    public static string HashTargetToken(string targetToken)
    {
        return Hash(targetToken);
    }

    public static string HashEvidenceRecord(string evidenceRecord)
    {
        return Hash(evidenceRecord);
    }

    private static string Hash(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();
    }
}