using System.Security.Cryptography;
using System.Text;
using speaking_service.Features.Roleplay;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class RoleplayProvenanceD08Tests
{
    private static string Sign(string secret, Guid userId, string sid, int idx, double? c, double? g, double? l, double? f, bool? off)
    {
        static string Fmt(double? v) => v.HasValue ? v.Value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) : "";
        var canonical = $"{userId}|{sid}|{idx}|{Fmt(c)}|{Fmt(g)}|{Fmt(l)}|{Fmt(f)}|{(off.HasValue ? (off.Value ? "1" : "0") : "")}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    [Fact]
    public void VerifyTurnProvenance_AcceptsValidAiAttestation_AndRejectsTamperedScore()
    {
        const string secret = "test-gateway-secret-32-chars-minimum";
        var userId = Guid.NewGuid();
        const string sid = "rp-sess-123";

        var sig = Sign(secret, userId, sid, 2, 0.8, 0.75, 0.7, 0.85, false);
        var validTurn = new RoleplayHistoryFeature.TurnInput(
            2, "user", "I would like to book a room.", DateTimeOffset.UtcNow,
            new RoleplayHistoryFeature.Feedback("Good", "Clear", "Natural", "Steady"),
            0.8, 0.75, 0.7, 0.85, false, sig);

        Assert.True(RoleplayHistoryFeature.VerifyTurnProvenance(secret, userId, sid, validTurn));

        // Tampering with grammar score invalidates HMAC attestation immediately.
        var tamperedTurn = validTurn with { GrammarScore = 1.0 };
        Assert.False(RoleplayHistoryFeature.VerifyTurnProvenance(secret, userId, sid, tamperedTurn));

        // Missing signature or different user fails verification cleanly.
        Assert.False(RoleplayHistoryFeature.VerifyTurnProvenance(secret, userId, sid, validTurn with { ScoreProvenanceSig = null }));
        Assert.False(RoleplayHistoryFeature.VerifyTurnProvenance(secret, Guid.NewGuid(), sid, validTurn));
    }
}
