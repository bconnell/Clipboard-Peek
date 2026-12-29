using System;
using System.Text.Json;

namespace ClipboardPeek.Validation;

/// <summary>
/// Validates the actual NuGet vulnerability report, independently of the
/// command exit code. A malformed, missing, or incomplete report is not a pass.
/// </summary>
internal static class ReleaseAudit
{
    public static void Verify(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("version", out JsonElement version) ||
            !version.TryGetInt32(out int schema) || schema != 1 ||
            !root.TryGetProperty("parameters", out JsonElement parameters) ||
            parameters.ValueKind != JsonValueKind.String ||
            parameters.GetString() is not string flags ||
            !flags.Contains("--vulnerable", StringComparison.Ordinal) ||
            !flags.Contains("--include-transitive", StringComparison.Ordinal) ||
            !root.TryGetProperty("sources", out JsonElement sources) ||
            sources.ValueKind != JsonValueKind.Array || sources.GetArrayLength() == 0 ||
            !root.TryGetProperty("projects", out JsonElement projects) ||
            projects.ValueKind != JsonValueKind.Array || projects.GetArrayLength() != 1)
        {
            throw new InvalidOperationException("Missing or unsupported NuGet audit evidence.");
        }

        foreach (JsonElement source in sources.EnumerateArray())
        {
            if (source.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(source.GetString(), UriKind.Absolute, out Uri? uri) ||
                uri.AbsoluteUri != "https://api.nuget.org/v3/index.json" || !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new InvalidOperationException("NuGet audit source differs from the reviewed official HTTPS feed.");
            }
        }

        JsonElement project = projects[0];
        if (project.ValueKind != JsonValueKind.Object ||
            !project.TryGetProperty("path", out JsonElement path) ||
            path.ValueKind != JsonValueKind.String ||
            path.GetString() is not string name ||
            !name.Replace('\\', '/').EndsWith("/ClipboardPeek.csproj", StringComparison.Ordinal) &&
            !name.Equals("ClipboardPeek.csproj", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Audit does not cover ClipboardPeek.csproj.");
        }

        Inspect(root);
    }

    private static void Inspect(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name.Equals("vulnerabilities", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("problems", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("errors", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("warnings", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind != JsonValueKind.Array ||
                        property.Value.GetArrayLength() != 0)
                    {
                        throw new InvalidOperationException("NuGet reported advisories or incomplete audit evidence.");
                    }
                }
                Inspect(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                Inspect(child);
            }
        }
    }
}
