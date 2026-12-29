using System.Security.Cryptography;
using System.Text;

namespace TripWarRoom.Domain.Services;

public static class InviteCodes
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Short, unambiguous invite code (no 0/O/1/I) in the AB-7Q2K shape used by the PRD.</summary>
    public static string Generate()
    {
        Span<byte> buffer = stackalloc byte[6];
        RandomNumberGenerator.Fill(buffer);
        var sb = new StringBuilder(7);
        for (var i = 0; i < buffer.Length; i++)
        {
            if (i == 2) sb.Append('-');
            sb.Append(Alphabet[buffer[i] % Alphabet.Length]);
        }
        return sb.ToString();
    }
}
