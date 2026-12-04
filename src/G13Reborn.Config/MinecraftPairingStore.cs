using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace G13Reborn.Config;

/// <summary>Remember only verified loopback pairing, encrypted with current-user Windows DPAPI.</summary>
internal static class MinecraftPairingStore
{
    internal sealed record Pairing(int Port, string Token);
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "G13Reborn", "minecraft-pairing.dat");

    internal static Pairing? Load()
    {
        try
        {
            if (!File.Exists(FilePath) || new FileInfo(FilePath).Length > 16384) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser);
            try
            {
                var pairing = JsonSerializer.Deserialize<Pairing>(bytes);
                return pairing is not null && Valid(pairing.Port, pairing.Token) ? pairing : null;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception) { return null; }
    }

    private static bool Valid(int port, string? token) =>
        port is >= 1024 and <= 65535 && token?.Length == 64 && token.All(Uri.IsHexDigit);

    internal static void Save(int port, string token)
    {
        if (!Valid(port, token)) throw new ArgumentException("Invalid pairing.");
        if (Load() == new Pairing(port, token)) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Pairing(port, token));
        try
        {
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, protectedBytes); File.Move(temp, FilePath, true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static void Forget() => File.Delete(FilePath);
}
