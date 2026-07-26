using System;
using System.Security.Cryptography;
using System.Text;
using UdotCASH.UcashPay;
using Xunit;

namespace UdotCASH.UcashPay.Tests;

/// <summary>
/// Offline tests for the pure paths of <see cref="UcashPayClient"/>: base-URL
/// normalization and the settlement-webhook HMAC verification. No HTTP is used.
/// </summary>
public class ClientTests
{
    private const string Secret = "whsec_test";

    /// <summary>Recompute the wire format the client expects, independently of the client code.</summary>
    private static string Sig(long t, string body, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(t + "." + body));
        var v1 = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        return $"t={t},v1={v1}";
    }

    [Fact]
    public void Constructor_StripsTrailingSlashAndAjaxPhpSuffix()
    {
        Assert.Equal("https://pay.u.cash", new UcashPayClient("tok", "https://pay.u.cash/").BaseUrl);
        Assert.Equal("https://pay.u.cash/payment", new UcashPayClient("tok", "https://pay.u.cash/payment/ajax.php").BaseUrl);
        Assert.Equal("https://pay.u.cash", new UcashPayClient("tok", "https://pay.u.cash/admin.php").BaseUrl);
    }

    [Fact]
    public void Constructor_DefaultsBaseUrlWhenNull()
    {
        Assert.Equal("https://pay.u.cash", new UcashPayClient("tok").BaseUrl);
    }

    [Fact]
    public void VerifyWebhook_AcceptsAFreshCorrectlySignedRequest()
    {
        var client = new UcashPayClient("tok");
        long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var body = "{\"amount\":25,\"currency\":\"USD\"}";
        var result = client.VerifyWebhook(body, Sig(t, body, Secret), Secret);
        Assert.True(result.Verified);
        Assert.Null(result.Error);
    }

    [Fact]
    public void VerifyWebhook_RejectsATamperedBody()
    {
        var client = new UcashPayClient("tok");
        long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = Sig(t, "original body", Secret);
        var result = client.VerifyWebhook("tampered body", sig, Secret);
        Assert.False(result.Verified);
        Assert.Equal("invalid HMAC signature", result.Error);
    }

    [Fact]
    public void VerifyWebhook_RejectsMissingTOrV1()
    {
        var client = new UcashPayClient("tok");
        var result = client.VerifyWebhook("body", "v1=abc", Secret);
        Assert.False(result.Verified);
        Assert.Equal("missing t or v1", result.Error);
    }

    [Fact]
    public void VerifyWebhook_RejectsAnExpiredTimestamp()
    {
        var client = new UcashPayClient("tok");
        long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 600; // outside the 300s window
        var body = "body";
        var result = client.VerifyWebhook(body, Sig(t, body, Secret), Secret);
        Assert.False(result.Verified);
        Assert.Equal("timestamp expired (>300s)", result.Error);
    }
}
