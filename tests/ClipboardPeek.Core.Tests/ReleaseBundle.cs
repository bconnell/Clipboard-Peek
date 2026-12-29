using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ClipboardPeek.Validation;

/// <summary>
/// Structural verification of a .NET version-6 single-file bundle.
/// This checks the published artifact, not native launch or GUI behavior.
/// </summary>
internal static class ReleaseBundle
{
    private static readonly byte[] Marker = Convert.FromHexString(
        "8B1202B96A612038727B930214D7A03213F5B9E6EFAE3318EE3B2DCE24B36AAE");

    public static string Verify(string path, string rid, string? expectedRuntime = null)
    {
        using FileStream stream = File.OpenRead(path);
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        VerifyPlatform(reader, rid);
        long marker = FindMarker(stream);
        stream.Position = marker - sizeof(long);
        long header = reader.ReadInt64();
        Require(header > marker + Marker.Length && header <= stream.Length - 12, "Invalid bundle header offset.");
        stream.Position = header;
        Require(reader.ReadUInt32() == 6 && reader.ReadUInt32() == 0, "Unsupported single-file bundle format.");
        int count = reader.ReadInt32();
        Require(count > 0 && count <= (stream.Length - header) / 26, "Invalid manifest entry count.");
        _ = ReadName(reader);
        long depsOffset = reader.ReadInt64();
        long depsSize = reader.ReadInt64();
        long runtimeOffset = reader.ReadInt64();
        long runtimeSize = reader.ReadInt64();
        _ = reader.ReadUInt64(); // Header flags.
        Dictionary<string, (long Offset, long Size)> entries = new(StringComparer.Ordinal);

        for (int i = 0; i < count; i++)
        {
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            long compressedSize = reader.ReadInt64();
            _ = reader.ReadByte(); // Entry kind; required names verified below.
            string name = ReadName(reader);
            Require(!Path.IsPathRooted(name) && !name.StartsWith("/", StringComparison.Ordinal) &&
                !name.Contains('\\') && !name.Contains(':') &&
                name.Split('/').All(part => part.Length > 0 && part != "." && part != ".."),
                "Unsafe manifest path.");
            Require(size >= 0 && compressedSize == 0 && offset > marker &&
                offset <= header && size <= header - offset,
                "Invalid or unsupported member range.");
            Require(entries.TryAdd(name, (offset, size)), "Duplicate manifest member.");
        }
        Require(stream.Position == stream.Length, "Unexpected data after bundle manifest.");
        long previousEnd = marker + Marker.Length;
        foreach (var member in entries.Values.OrderBy(value => value.Offset))
        {
            Require(member.Offset >= previousEnd, "Overlapping manifest members.");
            previousEnd = member.Offset + member.Size;
        }
        string[] mandatory = rid == "win-x64"
            ? ["ClipboardPeek.dll", "ClipboardPeek.Core.dll", "System.Private.CoreLib.dll",
               "Avalonia.Win32.dll", "libSkiaSharp.dll", "libHarfBuzzSharp.dll"]
            : ["ClipboardPeek.dll", "ClipboardPeek.Core.dll", "System.Private.CoreLib.dll",
               "Avalonia.X11.dll", "libSkiaSharp.so", "libHarfBuzzSharp.so"];
        foreach (string name in mandatory)
        {
            Require(entries.TryGetValue(name, out var entry) && entry.Size > 0, "Missing required bundle member: " + name);
        }
        Require(entries.TryGetValue("ClipboardPeek.deps.json", out var deps) &&
            deps == (depsOffset, depsSize), "Dependency manifest identity mismatch.");
        Require(entries.TryGetValue("ClipboardPeek.runtimeconfig.json", out var runtime) &&
            runtime == (runtimeOffset, runtimeSize) && runtimeSize > 0 &&
            runtimeSize <= int.MaxValue, "Runtime configuration identity mismatch.");

        stream.Position = runtimeOffset;
        using JsonDocument config = JsonDocument.Parse(reader.ReadBytes((int)runtimeSize));
        JsonElement frameworks = config.RootElement.GetProperty("runtimeOptions").GetProperty("includedFrameworks");
        string? version = null;
        foreach (JsonElement framework in frameworks.EnumerateArray())
        {
            if (framework.GetProperty("name").GetString() == "Microsoft.NETCore.App")
            {
                version = framework.GetProperty("version").GetString();
            }
        }
        Require(Version.TryParse(version, out Version? parsed) && parsed.Major == 10,
            "Bundled .NET 10 runtime not identified.");
        Require(expectedRuntime is null || expectedRuntime == version, "Bundled runtime does not match reviewed dependency inventory.");
        return $"Verified {rid} .NET {version} bundle: {count} manifest entries.";
    }

    private static string ReadName(BinaryReader reader)
    {
        int length = reader.Read7BitEncodedInt();
        // Files must have representable relative paths on supported platforms.
        // Check the actual remaining manifest before allocating.
        Require(length > 0 && length <= 32767 &&
            length <= reader.BaseStream.Length - reader.BaseStream.Position,
            "Invalid bundle name length.");
        return new UTF8Encoding(false, true).GetString(reader.ReadBytes(length));
    }

    private static long FindMarker(FileStream stream)
    {
        stream.Position = 0;
        byte[] buffer = new byte[64 * 1024 + Marker.Length - 1];
        int tail = 0;
        long consumed = 0;
        long match = -1;
        int read;
        while ((read = stream.Read(buffer, tail, buffer.Length - tail)) != 0)
        {
            ReadOnlySpan<byte> chunk = buffer.AsSpan(0, tail + read);
            int cursor = 0;
            while (cursor <= chunk.Length - Marker.Length)
            {
                int found = chunk[cursor..].IndexOf(Marker);
                if (found < 0) break;
                long absolute = consumed - tail + cursor + found;
                Require(match < 0 || match == absolute, "Multiple single-file markers.");
                match = absolute;
                cursor += found + Marker.Length;
            }
            consumed += read;
            tail = Math.Min(Marker.Length - 1, chunk.Length);
            chunk[^tail..].CopyTo(buffer);
        }
        Require(match >= sizeof(long), "Single-file bundle marker is missing.");
        return match;
    }

    private static void VerifyPlatform(BinaryReader reader, string rid)
    {
        Stream stream = reader.BaseStream;
        Require(stream.Length >= 64, "Executable file too short.");
        if (rid == "win-x64")
        {
            Require(reader.ReadUInt16() == 0x5A4D, "Windows MZ signature missing.");
            stream.Position = 0x3C;
            int pe = reader.ReadInt32();
            Require(pe >= 64 && pe <= stream.Length - 94, "Invalid PE header offset.");
            stream.Position = pe;
            Require(reader.ReadUInt32() == 0x00004550 && reader.ReadUInt16() == 0x8664, "Expected AMD64 PE.");
            stream.Position = pe + 24;
            Require(reader.ReadUInt16() == 0x20B, "Expected PE32+.");
            stream.Position = pe + 24 + 68;
            Require(reader.ReadUInt16() == 2, "Expected GUI subsystem.");
        }
        else if (rid == "linux-x64")
        {
            Require(reader.ReadUInt32() == 0x464C457F && reader.ReadByte() == 2 && reader.ReadByte() == 1,
                "Expected little-endian 64-bit ELF.");
            stream.Position = 18;
            Require(reader.ReadUInt16() == 62, "Expected x86_64 ELF.");
        }
        else
        {
            throw new InvalidOperationException("Unsupported runtime identifier.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
