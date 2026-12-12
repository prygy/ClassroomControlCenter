using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ClassroomAgent.Security;

public static class SecureCommandSecurity
{
    private const string KeyPath = @"C:\ProgramData\ClassroomAgent\Security\ccc-hmac.key";
    private static readonly ConcurrentDictionary<string, long> UsedNonces = new(StringComparer.Ordinal);
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);
    private static byte[]? _key;
    private static readonly object KeyLock = new();

    public static bool TryProvisionFromConsole()
    {
        Console.WriteLine("Введите общий секрет CCC (Base64, не менее 32 случайных байт):");
        string? value = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(value))
        {
            Console.Error.WriteLine("Секрет не задан.");
            return false;
        }

        try
        {
            byte[] key = Convert.FromBase64String(value.Trim());
            if (key.Length < 32)
            {
                Console.Error.WriteLine("Секрет должен содержать минимум 32 байта.");
                CryptographicOperations.ZeroMemory(key);
                return false;
            }

            byte[] protectedKey = ProtectedData.Protect(key, null, DataProtectionScope.LocalMachine);
            string? directory = Path.GetDirectoryName(KeyPath);
            if (directory is null) return false;
            Directory.CreateDirectory(directory);
            using (var acl = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "icacls.exe"),
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { directory, "/inheritance:r", "/grant:r", "*S-1-5-18:(OI)(CI)F", "*S-1-5-32-544:(OI)(CI)F" }
            }))
            {
                if (acl is null) throw new InvalidOperationException("Не удалось запустить настройку ACL.");
                acl.WaitForExit();
                if (acl.ExitCode != 0) throw new InvalidOperationException("Не удалось ограничить доступ к каталогу ключа.");
            }
            File.WriteAllBytes(KeyPath, protectedKey);
            lock (KeyLock)
            {
                if (_key is not null) CryptographicOperations.ZeroMemory(_key);
                _key = key;
            }
            Console.WriteLine("Защищённый ключ сохранён для LocalSystem/LocalMachine.");
            return true;
        }
        catch (FormatException)
        {
            Console.Error.WriteLine("Неверный формат Base64.");
            return false;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Не удалось сохранить ключ: {ex.Message}");
            return false;
        }
    }

    public static bool Verify(string? timestampText, string? nonce, string? signature, byte[] body)
    {
        if (string.IsNullOrWhiteSpace(timestampText) ||
            string.IsNullOrWhiteSpace(nonce) ||
            string.IsNullOrWhiteSpace(signature) ||
            nonce.Length is < 32 or > 128 ||
            !nonce.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            signature.Length != 64)
            return false;

        if (!long.TryParse(timestampText, NumberStyles.None, CultureInfo.InvariantCulture, out long timestamp))
            return false;

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long skew = (long)AllowedClockSkew.TotalSeconds;
        if (timestamp < now - skew || timestamp > now + skew)
            return false;

        byte[]? key = GetKey();
        if (key is null) return false;

        byte[] supplied;
        try { supplied = Convert.FromHexString(signature); }
        catch (FormatException) { return false; }

        byte[] prefix = Encoding.UTF8.GetBytes(timestampText + "\n" + nonce + "\n");
        byte[] message = new byte[prefix.Length + body.Length];
        Buffer.BlockCopy(prefix, 0, message, 0, prefix.Length);
        Buffer.BlockCopy(body, 0, message, prefix.Length, body.Length);

        byte[] expected = HMACSHA256.HashData(key, message);
        bool valid = CryptographicOperations.FixedTimeEquals(expected, supplied);
        CryptographicOperations.ZeroMemory(message);
        CryptographicOperations.ZeroMemory(expected);
        CryptographicOperations.ZeroMemory(supplied);
        if (!valid) return false;

        CleanupNonces(now);
        return UsedNonces.TryAdd(nonce, now + (long)AllowedClockSkew.TotalSeconds);
    }

    private static byte[]? GetKey()
    {
        lock (KeyLock)
        {
            if (_key is not null) return _key;
            try
            {
                if (!File.Exists(KeyPath)) return null;
                _key = ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), null, DataProtectionScope.LocalMachine);
                return _key.Length >= 32 ? _key : null;
            }
            catch { return null; }
        }
    }

    private static void CleanupNonces(long now)
    {
        foreach (var item in UsedNonces)
            if (item.Value < now)
                UsedNonces.TryRemove(item.Key, out _);
    }
}
