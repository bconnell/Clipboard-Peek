using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClipboardPeek.Validation;

/// <summary>
/// Independently compares the release restore graph, package archive bytes and
/// retained license notices to the reviewed portable dependency inventory.
/// </summary>
internal static class ReleaseDependencies
{
    public static string Verify(string rid, string assetsPath, string inventoryPath, string sdkVersion)
    {
        using JsonDocument assetsDocument = JsonDocument.Parse(File.ReadAllText(assetsPath));
        using JsonDocument inventoryDocument = JsonDocument.Parse(File.ReadAllText(inventoryPath));
        JsonElement assets = assetsDocument.RootElement;
        JsonElement inventory = inventoryDocument.RootElement;
        Require(inventory.GetProperty("schema").GetInt32() == 1, "Unsupported dependency inventory.");
        Require(sdkVersion == inventory.GetProperty("sdkVersion").GetString(),
            "SDK changed; review new runtime and notices before release.");
        Require(rid is "win-x64" or "linux-x64", "Unsupported target.");
        JsonElement target = assets.GetProperty("targets").GetProperty("net10.0/" + rid);
        JsonElement libraries = assets.GetProperty("libraries");
        string[] folders = assets.GetProperty("packageFolders").EnumerateObject()
            .Select(property => property.Name).ToArray();
        Require(folders.Length > 0, "Package cache not identified.");

        // The signed NuGet archive hash and the unsigned content hash are
        // different authorities; do not compare one to the other.
        HashSet<string> actual = target.EnumerateObject()
            .Where(property => property.Value.GetProperty("type").GetString() == "package")
            .Select(property => property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        JsonElement noticeFiles = inventory.GetProperty("files");
        int count = 0;
        foreach (JsonElement package in inventory.GetProperty("packages").EnumerateArray())
        {
            if (!package.GetProperty("targets").EnumerateArray().Any(value => value.GetString() == rid))
                continue;
            string id = package.GetProperty("id").GetString()!;
            Require(actual.Remove(id), "Missing, duplicate or changed package: " + id);
            Require(libraries.GetProperty(id).GetProperty("sha512").GetString() ==
                package.GetProperty("contentSha512").GetString(), "NuGet content identity changed: " + id);
            Require(!string.IsNullOrWhiteSpace(package.GetProperty("license").GetString()), "Package license identity missing: " + id);
            VerifyNoticeReferences(package, noticeFiles);
            VerifyArchive(package, folders, libraries.GetProperty(id).GetProperty("files")
                .EnumerateArray().Select(file => file.GetString()!)
                .Where(file => !file.Equals(".nupkg.metadata", StringComparison.Ordinal) &&
                    !file.EndsWith(".nupkg.sha512", StringComparison.OrdinalIgnoreCase)));
            count++;
        }
        Require(actual.Count == 0 && count > 0, "Unreviewed resolved package exists.");

        JsonElement runtime = inventory.GetProperty("runtimePacks").GetProperty(rid);
        string runtimeId = runtime.GetProperty("id").GetString()!;
        string version = inventory.GetProperty("runtimeVersion").GetString()!;
        Require(runtimeId == "Microsoft.NETCore.App.Runtime." + rid + "/" + version,
            "Runtime inventory identity mismatch.");
        JsonElement download = assets.GetProperty("project").GetProperty("frameworks")
            .GetProperty("net10.0").GetProperty("downloadDependencies");
        Require(download.EnumerateArray().Any(item =>
            item.GetProperty("name").GetString() == "Microsoft.NETCore.App.Runtime." + rid &&
            item.GetProperty("version").GetString() == "[" + version + ", " + version + "]"),
            "Restored runtime does not match the reviewed version.");
        VerifyNoticeReferences(runtime, noticeFiles);
        VerifyArchive(runtime, folders);
        if (runtime.TryGetProperty("host", out JsonElement host))
        {
            VerifyNoticeReferences(host, noticeFiles);
            VerifyArchive(host, folders);
        }

        string licenseRoot = Path.GetDirectoryName(Path.GetFullPath(inventoryPath))!;
        HashSet<string> notices = Directory.EnumerateFiles(licenseRoot)
            .Select(path => Path.GetFileName(path)!).ToHashSet(StringComparer.Ordinal);
        notices.Remove(Path.GetFileName(inventoryPath));
        foreach (JsonProperty file in inventory.GetProperty("files").EnumerateObject())
        {
            Require(IsSegment(file.Name) && notices.Remove(file.Name), "Missing or unsafe notice file.");
            using FileStream stream = File.OpenRead(Path.Combine(licenseRoot, file.Name));
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            Require(string.Equals(hash, file.Value.GetString(), StringComparison.OrdinalIgnoreCase),
                "License notice hash changed: " + file.Name);
        }
        Require(notices.Count == 0, "Unreviewed notice file exists.");
        return $"Verified {count} resolved NuGet package identities, {rid} runtime archive and all reviewed license notices.";
    }

    private static void VerifyNoticeReferences(JsonElement record, JsonElement files)
    {
        JsonElement references = record.GetProperty("notices");
        Require(references.ValueKind == JsonValueKind.Array && references.GetArrayLength() > 0,
            "Missing reviewed notice references.");
        foreach (JsonElement reference in references.EnumerateArray())
        {
            string name = reference.GetString() ?? string.Empty;
            Require(IsSegment(name) && files.TryGetProperty(name, out _), "Unregistered notice reference.");
        }
    }

    public static string ReadRuntimeVersion(string inventoryPath)
    {
        using JsonDocument inventory = JsonDocument.Parse(File.ReadAllText(inventoryPath));
        return inventory.RootElement.GetProperty("runtimeVersion").GetString()
            ?? throw new InvalidOperationException("Runtime version missing.");
    }

    private static void VerifyArchive(JsonElement record, string[] folders, IEnumerable<string>? packageFiles = null)
    {
        string id = record.GetProperty("id").GetString()!;
        string[] parts = id.Split('/');
        Require(parts.Length == 2 && parts.All(IsSegment), "Invalid package identity.");
        string package = parts[0].ToLowerInvariant();
        string version = parts[1].ToLowerInvariant();
        string? directory = folders.Select(folder => Path.Combine(folder, package, version))
            .FirstOrDefault(path => File.Exists(Path.Combine(path, ".nupkg.metadata")));
        Require(directory is not null, "Package is not in the restored cache: " + id);
        using JsonDocument metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!, ".nupkg.metadata")));
        Require(metadata.RootElement.GetProperty("contentHash").GetString() == record.GetProperty("contentSha512").GetString() &&
            metadata.RootElement.GetProperty("source").GetString() == "https://api.nuget.org/v3/index.json" &&
            record.GetProperty("source").GetString() == "https://api.nuget.org/v3/index.json",
            "Package content or source identity mismatch: " + id);
        using FileStream archive = File.OpenRead(Path.Combine(directory!, package + "." + version + ".nupkg"));
        Require(Convert.ToBase64String(SHA512.HashData(archive)) == record.GetProperty("archiveSha512").GetString(),
            "Package archive hash mismatch: " + id);
        archive.Position = 0;
        using ZipArchive packageZip = new(archive, ZipArchiveMode.Read, leaveOpen: true);
        // The restore graph alone cannot detect a modified extracted DLL or
        // build target. Verify extracted package members against the pinned
        // signed archive before the release compile. Runtime packs have no
        // libraries entry, so select their executable/data payload.
        IEnumerable<string> names = packageFiles ??
            packageZip.Entries.Where(entry => entry.Name.Length > 0 &&
                (entry.FullName.StartsWith("runtimes/", StringComparison.Ordinal) ||
                 entry.FullName.StartsWith("data/", StringComparison.Ordinal) ||
                 entry.FullName.StartsWith("tools/", StringComparison.Ordinal)))
            .Select(entry => entry.FullName);
        foreach (string member in names)
        {
            Require(!Path.IsPathRooted(member) && !member.Contains('\\') && !member.Contains(':') &&
                member.Split('/').All(part => part.Length > 0 && part != "." && part != ".."),
                "Unsafe package member path.");
            ZipArchiveEntry? entry = packageZip.GetEntry(member);
            if (entry is null && member.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
            {
                // NuGet normalizes the installed nuspec filename to the
                // lowercase package ID. Resolve only that known normalization.
                ZipArchiveEntry[] matching = packageZip.Entries.Where(candidate =>
                    string.Equals(candidate.FullName, member, StringComparison.OrdinalIgnoreCase)).ToArray();
                Require(matching.Length == 1, "Ambiguous or missing normalized nuspec.");
                entry = matching[0];
            }
            Require(entry is not null, "Package cache references unpinned member: " + member);
            string extracted = Path.Combine(directory!, member);
            Require(File.Exists(extracted), "Missing extracted package member: " + member);
            using Stream original = entry!.Open();
            using FileStream cached = File.OpenRead(extracted);
            Require(cached.Length == entry.Length &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(original), SHA256.HashData(cached)),
                "Extracted package member differs from pinned archive: " + member);
        }
    }

    private static bool IsSegment(string name) => name is not "." and not ".." &&
        Regex.IsMatch(name, "^[A-Za-z0-9._-]+$");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
