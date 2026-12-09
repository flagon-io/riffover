using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Riffover.Update;

/// <summary>
/// Checks a downloaded installer's Authenticode signature before the updater runs it. CI publishes the signer's name
/// with each signed build (latest.json, installer.signer); from then on an installer runs only when Windows trusts its
/// signature (WinVerifyTrust, the same check SmartScreen and the shell make) and the signing certificate names that
/// signer, issued under the certificate authority Flagon signs with (<see cref="Roots"/>), so another company that got a
/// certificate with the same name elsewhere can't sign an update. Unsigned builds carry no signer and are checked by
/// their SHA-256 alone, as before. Engine-free.
/// </summary>
public static class InstallerSignature
{
    /// <summary>
    /// The root certificate authorities an update's signing certificate may chain to, by common name: Microsoft's
    /// identity-verified code signing, which Azure Artifact Signing issues under (docs/next-up.md, "Sign the Windows
    /// builds"). WinVerifyTrust has already checked that the chain is trusted, so a name can't be faked by a root
    /// Windows doesn't trust.
    /// </summary>
    public static readonly string[] Roots = { "Microsoft Identity Verification Root Certificate Authority 2020" };

    /// <summary>Null when the file is signed by <paramref name="signer"/> and Windows trusts the signature; otherwise why not.</summary>
    public static string? Check(string path, string signer)
    {
        if (!OperatingSystem.IsWindows())
        {
            return "installers are only checked on Windows";
        }

        var trust = WinVerifyTrust(path);
        if (trust != 0)
        {
            return $"Windows doesn't trust its signature (0x{trust:X8})";
        }

        string subject;
        try
        {
#pragma warning disable SYSLIB0057 // the signer of a signed file; X509CertificateLoader doesn't read Authenticode
            using var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            subject = cert.Subject;
            if (!SignedBy(subject, signer))
            {
                return $"it's signed by someone else ({subject})";
            }

            using var leaf = X509CertificateLoader.LoadCertificate(cert.GetRawCertData());
            var root = RootOf(leaf);
            return root != null && Roots.Contains(root, StringComparer.Ordinal) ? null : $"its certificate comes from another authority ({root ?? "unknown"})";
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.IO.IOException)
        {
            return "it isn't signed";
        }
    }

    /// <summary>
    /// The common name of the root <paramref name="leaf"/> chains to (self-signed, at the top), or null. Expiry is
    /// ignored: Artifact Signing certificates last days, and a timestamped signature outlives them. Revocation was
    /// WinVerifyTrust's to check. <paramref name="extra"/> and <paramref name="trust"/> are for tests (a chain of their own).
    /// </summary>
    public static string? RootOf(X509Certificate2 leaf, X509Certificate2Collection? extra = null, X509Certificate2Collection? trust = null)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid;
        if (extra != null)
        {
            chain.ChainPolicy.ExtraStore.AddRange(extra);
        }

        if (trust != null)
        {
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.AddRange(trust);
        }

        chain.Build(leaf);
        if (chain.ChainElements.Count == 0)
        {
            return null;
        }

        var top = chain.ChainElements[^1].Certificate;
        return top.SubjectName.RawData.AsSpan().SequenceEqual(top.IssuerName.RawData) ? top.GetNameInfo(X509NameType.SimpleName, false) : null;
    }

    /// <summary>
    /// Whose signature an update must carry: always <paramref name="ours"/>, when the manifest names any signer or
    /// this copy is itself signed; else none. The manifest can ask for the check but never name someone else.
    /// </summary>
    public static string? Required(string? manifestSigner, bool selfSigned, string ours) =>
        !string.IsNullOrEmpty(manifestSigner) || selfSigned ? ours : null;

    /// <summary>The certificate's subject names this signer as its organization or common name.</summary>
    public static bool SignedBy(string subject, string signer)
    {
        if (signer.Length == 0)
        {
            return false;
        }

        X500DistinguishedName name;
        try
        {
            name = new X500DistinguishedName(subject);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }

        foreach (var part in name.Format(true).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && part[..eq].Trim() is "CN" or "O" && Unquote(part[(eq + 1)..].Trim()).Equals(signer, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string Unquote(string v) => v.Length >= 2 && v[0] == '"' && v[^1] == '"' ? v[1..^1] : v;

    // --- WinVerifyTrust ------------------------------------------------------------------------------------------

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo
    {
        public uint Size;
        public string Path;
        public IntPtr Handle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;          // 2: no UI
        public uint RevocationChecks;  // 0: none (offline-friendly; the chain is still checked)
        public uint UnionChoice;       // 1: a file
        public IntPtr File;
        public uint StateAction;       // 1: verify, 2: close
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, IntPtr data);

    private static int WinVerifyTrust(string path)
    {
        var file = new FileInfo { Size = (uint)Marshal.SizeOf<FileInfo>(), Path = path };
        var filePtr = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        var dataPtr = Marshal.AllocHGlobal(Marshal.SizeOf<TrustData>());
        try
        {
            Marshal.StructureToPtr(file, filePtr, false);
            var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1, File = filePtr, StateAction = 1 };
            Marshal.StructureToPtr(data, dataPtr, false);
            var result = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, dataPtr);
            data = Marshal.PtrToStructure<TrustData>(dataPtr);
            data.StateAction = 2; // release what the check held
            Marshal.StructureToPtr(data, dataPtr, true);
            WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, dataPtr);
            return result;
        }
        finally
        {
            Marshal.DestroyStructure<FileInfo>(filePtr);
            Marshal.FreeHGlobal(filePtr);
            Marshal.FreeHGlobal(dataPtr);
        }
    }
}
