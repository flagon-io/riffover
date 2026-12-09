using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Riffover.Update;

namespace Riffover.Tests.Update;

/// <summary>The updater's issuer pin: an update's signing certificate must chain to a root in <see cref="InstallerSignature.Roots"/>.</summary>
public sealed class InstallerRootTests
{
    private static (X509Certificate2 Root, X509Certificate2 Leaf) Chain(string rootName)
    {
        using var rootKey = RSA.Create(2048);
        var rootReq = new CertificateRequest($"CN={rootName}, O=Test", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        var root = rootReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddYears(1));

        using var leafKey = RSA.Create(2048);
        var leafReq = new CertificateRequest("CN=\"Flagon, Inc.\", O=\"Flagon, Inc.\"", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        // Artifact Signing certificates last days: this one has already run out, as a timestamped signature's may have.
        var leaf = leafReq.Create(root, DateTimeOffset.UtcNow.AddDays(-5), DateTimeOffset.UtcNow.AddDays(-2), new byte[] { 1, 2, 3, 4 });
        return (root, leaf);
    }

    [Fact]
    public void The_root_a_certificate_chains_to_is_named()
    {
        var (root, leaf) = Chain(InstallerSignature.Roots[0]);
        using (root)
        using (leaf)
        {
            Assert.Equal(InstallerSignature.Roots[0], InstallerSignature.RootOf(leaf, trust: new X509Certificate2Collection(root)));
        }
    }

    [Fact]
    public void A_certificate_from_another_authority_isnt_pinned()
    {
        var (root, leaf) = Chain("Some Other Root CA");
        using (root)
        using (leaf)
        {
            var name = InstallerSignature.RootOf(leaf, trust: new X509Certificate2Collection(root));
            Assert.Equal("Some Other Root CA", name);
            Assert.DoesNotContain(name, InstallerSignature.Roots);
        }
    }

    [Fact]
    public void A_chain_that_stops_short_of_a_root_has_none()
    {
        var (root, leaf) = Chain(InstallerSignature.Roots[0]);
        using (root)
        using (leaf)
        {
            Assert.Null(InstallerSignature.RootOf(leaf, trust: new X509Certificate2Collection())); // the root isn't known
        }
    }
}
