using System.Text.Json;

namespace Shared.PublicContracts.Contracts.Taxonomy;

/// <summary>Acoustic model output is a diagnostic, not an objective question answer or an IELTS band.</summary>
public static class AcousticDiagnosticEvidence
{
    public const string FullCoveragePolicy = "ens3_full_coverage_v1";
    public static string ProvenanceLabel => $"{EvidenceSource.Ens3Acoustic}:{FullCoveragePolicy}";

    public static bool IsAcoustic(string? skill, string? source) =>
        string.Equals(skill, "PRONUNCIATION", StringComparison.OrdinalIgnoreCase)
        || string.Equals(source, EvidenceSource.Ens3Acoustic, StringComparison.OrdinalIgnoreCase);

    // No retrospective inference from legacy metrics-only provenance or absent/partial data.
    public static bool HasQualifiedCoverage(string? provenanceJson)
    {
        if (string.IsNullOrWhiteSpace(provenanceJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(provenanceJson);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("scorer", out var scorer) && scorer.ValueKind == JsonValueKind.String
                && scorer.GetString() == FullCoveragePolicy
                && root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                && status.GetString() == "completed"
                && root.TryGetProperty("coverage_verified", out var verified) && verified.ValueKind == JsonValueKind.True
                && root.TryGetProperty("phones_total", out var total) && total.ValueKind == JsonValueKind.Number
                && total.TryGetInt32(out var n) && n > 0
                && root.TryGetProperty("phones_analyzed", out var analyzed) && analyzed.ValueKind == JsonValueKind.Number
                && analyzed.TryGetInt32(out var m) && m == n;
        }
        catch (JsonException) { return false; }
    }
}
