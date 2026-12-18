using System;
using System.Security.Cryptography;
using System.Text;

namespace ProjectPhoton.Core.Networking
{
    /// <summary>
    /// Generates and validates unambiguous private room codes (excludes 0/O, 1/I/L).
    /// </summary>
    public static class RoomCodeGenerator
    {
        private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        public static string Generate(int length = 6)
        {
            int clamped = length < 4 ? 4 : (length > 10 ? 10 : length);
            var bytes = new byte[clamped];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            var sb = new StringBuilder(clamped);
            for (int i = 0; i < clamped; i++)
            {
                sb.Append(Alphabet[bytes[i] % Alphabet.Length]);
            }

            return sb.ToString();
        }

        public static string Normalize(string roomCode)
        {
            return string.IsNullOrWhiteSpace(roomCode)
                ? string.Empty
                : roomCode.Trim().ToUpperInvariant();
        }

        public static bool IsValid(string roomCode, int minLength = 4, int maxLength = 10)
        {
            string normalized = Normalize(roomCode);
            if (normalized.Length < minLength || normalized.Length > maxLength)
            {
                return false;
            }

            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                bool isAllowed = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
                if (!isAllowed)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
