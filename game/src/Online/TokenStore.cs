using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Riffover.Online;

/// <summary>
/// The game's sign-in for one player: the device session's tokens (docs/accounts-and-scores.md) and who
/// they belong to. The refresh token rotates on every refresh, so the whole record is saved each time.
/// </summary>
public sealed record AccountTokens
{
    public string AccessToken { get; init; } = "";
    public string RefreshToken { get; init; } = "";
    public DateTime AccessExpiresAt { get; init; }
    public string Username { get; init; } = "";
    public string DisplayName { get; init; } = "";

    /// <summary>Never print tokens: logs end up in bug reports.</summary>
    public override string ToString() => $"AccountTokens {{ Username = {Username} }}";
}

/// <summary>
/// Where the tokens live between runs: the operating system's protected storage, never a plain file.
/// Windows: DPAPI (current user). macOS (Keychain) and Linux (libsecret) are planned behind the same
/// interface; until then those builds keep the sign-in for the session only.
/// </summary>
public interface ITokenStore
{
    AccountTokens? Load();
    void Save(AccountTokens tokens);
    void Clear();

    /// <summary>False when sign-ins last only until the game closes (no secure storage on this OS yet).</summary>
    bool Persistent { get; }
}

public static class TokenStores
{
    /// <summary>The best store for this OS. <paramref name="path"/> is where the protected blob goes (user://account.bin).</summary>
    public static ITokenStore Create(string path) => OperatingSystem.IsWindows() ? new DpapiTokenStore(path) : new MemoryTokenStore();

    internal static byte[] Serialize(AccountTokens t) => JsonSerializer.SerializeToUtf8Bytes(t);

    internal static AccountTokens? Deserialize(byte[] bytes)
    {
        try
        {
            var t = JsonSerializer.Deserialize<AccountTokens>(bytes);
            return t is { RefreshToken.Length: > 0 } ? t : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Keeps the sign-in in memory only (tests, and OSes without a secure store yet).</summary>
public sealed class MemoryTokenStore : ITokenStore
{
    private AccountTokens? _tokens;

    public bool Persistent => false;

    public AccountTokens? Load() => _tokens;

    public void Save(AccountTokens tokens) => _tokens = tokens;

    public void Clear() => _tokens = null;
}

/// <summary>
/// Windows: the tokens encrypted with DPAPI for the signed-in Windows user (CryptProtectData, no NuGet
/// package), so another account on the PC (or the file copied elsewhere) can't read them.
/// </summary>
public sealed class DpapiTokenStore : ITokenStore
{
    private readonly string _path;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("riffover-account");

    public DpapiTokenStore(string path)
    {
        _path = path;
    }

    public bool Persistent => true;

    public AccountTokens? Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            var plain = Unprotect(File.ReadAllBytes(_path));
            return plain == null ? null : TokenStores.Deserialize(plain);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(AccountTokens tokens)
    {
        var blob = Protect(TokenStores.Serialize(tokens)) ?? throw new InvalidOperationException("Windows couldn't protect the sign-in.");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var part = _path + ".part";
        File.WriteAllBytes(part, blob);
        File.Move(part, _path, overwrite: true);
    }

    public void Clear()
    {
        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob input, string? description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);

    private const int UiForbidden = 0x1;

    private static byte[]? Protect(byte[] plain) => Run(plain, protect: true);

    private static byte[]? Unprotect(byte[] blob) => Run(blob, protect: false);

    private static byte[]? Run(byte[] data, bool protect)
    {
        var input = GCHandle.Alloc(data, GCHandleType.Pinned);
        var entropy = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var inBlob = new DataBlob { Size = data.Length, Data = input.AddrOfPinnedObject() };
            var entBlob = new DataBlob { Size = Entropy.Length, Data = entropy.AddrOfPinnedObject() };
            var ok = protect
                ? CryptProtectData(ref inBlob, "Riffover", ref entBlob, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, UiForbidden, out outBlob);
            if (!ok)
            {
                return null;
            }

            try
            {
                var result = new byte[outBlob.Size];
                Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
                return result;
            }
            finally
            {
                LocalFree(outBlob.Data);
            }
        }
        finally
        {
            input.Free();
            entropy.Free();
        }
    }
}
