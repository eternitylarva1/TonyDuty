using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace Sts2ModSafety;

internal sealed record GameGateResult(bool Allowed, string Detail, string? Version, string? AssemblyHash);

/// <summary>
/// Startup-only allowlist. This file is compiled into each mod (no shared runtime dependency).
/// New releases, changed binaries and unreadable identity all leave the mod inactive.
/// Do not infer compatibility from a minimum version or a branch name.
/// </summary>
internal static class SupportedGameGate
{
    internal const string PublicHash = "A1F9E653F1E28E4076558FEE1E60D218619CB7E057B887C6417F62C62C6D7A52";
    internal const string BetaHash = "0861BFA1DF347538D932F22D580E75420F08082792EB914E53B4882764ACDBE9";
    internal const string Public1111Hash = "3FB1FA1BF0249087B706A5D0F062A60579E2F5B08DF4EE477DDD6F2607F654D5";
    internal const string Beta1140Hash = "DDCEB87905B6096DEB7BE975922E24A53992453675DF26DF545B1C46B1826C5D";
    internal const string Public1150Hash = "395DC11003EA6ABED934D9CE13CEC62C151715B30399A0D7805978A4E3BDBBF0";
    private const BindingFlags Properties = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Static | BindingFlags.Instance;

    internal static GameGateResult Check(Assembly gameAssembly, params string[] supportedVersions) =>
        Evaluate(() => ReadVersion(gameAssembly), () => ReadHash(gameAssembly), supportedVersions);

    internal static GameGateResult Evaluate(Func<string?> readVersion, Func<string> readHash,
        IReadOnlyCollection<string> supportedVersions)
    {
        string? version = null;
        string? hash = null;
        try
        {
            // Check release first: an update can replace resources without replacing sts2.dll.
            version = readVersion();
            string? normalized = version?.StartsWith('v') == true ? version[1..] : version;
            string? expected = normalized switch
            {
                "0.107.1" => PublicHash,
                "0.111.0" => BetaHash,
                "0.111.1" => Public1111Hash,
                "0.114.0" => Beta1140Hash,
                "0.115.0" => Public1150Hash,
                _ => null
            };
            if (expected is null || !supportedVersions.Contains(normalized!, StringComparer.Ordinal))
                return new(false, $"Inactive: game release '{version ?? "<missing>"}' is not verified for this mod. Waiting for a compatibility update.", version, null);

            hash = readHash();
            if (!string.Equals(hash, expected, StringComparison.OrdinalIgnoreCase))
                return new(false, $"Inactive: game release {version} has an unverified assembly fingerprint. Waiting for a compatibility update.", version, hash);
            return new(true, $"Verified game release {version} and assembly fingerprint.", version, hash);
        }
        catch (Exception error)
        {
            while (error is TargetInvocationException { InnerException: not null }) error = error.InnerException;
            return new(false, $"Inactive: game identity could not be verified ({error.GetType().Name}: {error.Message}).", version, hash);
        }
    }

    private static string ReadHash(Assembly assembly)
    {
        if (string.IsNullOrWhiteSpace(assembly.Location)) throw new IOException("Game assembly location is unavailable.");
        using var stream = File.OpenRead(assembly.Location);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string? ReadVersion(Assembly assembly)
    {
        // Let the game's release reader locate release_info.json, including macOS app bundles.
        // Reflection contains missing/changed APIs before any game-specific startup is called.
        Type manager = assembly.GetType("MegaCrit.Sts2.Core.Debug.ReleaseInfoManager", throwOnError: true)!;
        object instance = GetProperty(manager, "Instance", true).GetValue(null)
            ?? throw new InvalidDataException("ReleaseInfoManager.Instance is missing.");
        PropertyInfo releaseProperty = GetProperty(manager, "ReleaseInfo", false);
        object release = releaseProperty.GetValue(instance)
            ?? throw new InvalidDataException("Game release info is missing.");
        PropertyInfo version = GetProperty(releaseProperty.PropertyType, "Version", false);
        if (version.PropertyType != typeof(string)) throw new InvalidDataException("Game release version is not a string.");
        return (string?)version.GetValue(release);
    }

    private static PropertyInfo GetProperty(Type type, string name, bool isStatic)
    {
        PropertyInfo? property = type.GetProperty(name, Properties);
        if (property?.GetMethod is not { } getter || getter.IsStatic != isStatic || getter.GetParameters().Length != 0)
            throw new MissingMemberException(type.FullName, name);
        return property;
    }
}
