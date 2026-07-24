using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace UdotCASH.UcashPay;

/// <summary>U.CASH Pay client. Create crypto + card checkouts and verify settlement webhooks. Non-custodial.</summary>
public sealed class UcashPayClient
{
    private const string DefaultBaseUrl = "https://pay.u.cash";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public string CloudToken { get; }
    public string BaseUrl { get; }

    public UcashPayClient(string cloudToken, string? baseUrl = null)
    {
        CloudToken = cloudToken;
        var b = (baseUrl ?? DefaultBaseUrl).Trim().TrimEnd('/');
        b = System.Text.RegularExpressions.Regex.Replace(b, "/(admin|ajax|api)\\.php$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        BaseUrl = string.IsNullOrEmpty(b) ? DefaultBaseUrl : b;
    }

    public sealed class CheckoutResult
    {
        public bool Ok;
        public string PaymentUrl = "";
        public long? TransactionId;
        public string? Message;
    }

    /// <summary>Create a hosted U.CASH Pay checkout (idempotent per externalReference).</summary>
    public async Task<CheckoutResult> CreateCheckoutAsync(string amount, string currency, string externalReference, string title = "", string redirectUrl = "")
    {
        var values = new Dictionary<string, string>
        {
            { "function", "create-transaction" },
            { "amount", amount },
            { "currency_code", currency },
            { "cryptocurrency_code", "" },
            { "external_reference", externalReference },
            { "title", title },
            { "redirect", redirectUrl },
            { "cloud", CloudToken },
            { "idempotent", "1" },
        };
        var resp = await Http.PostAsync(BaseUrl + "/payment/ajax.php", new FormUrlEncodedContent(values));
        var body = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var res = new CheckoutResult
        {
            Ok = root.TryGetProperty("success", out var s) && s.GetBoolean(),
            Message = root.TryGetProperty("message", out var m) ? m.GetString() : null,
        };

        if (root.TryGetProperty("response", out var response) && response.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in response.EnumerateArray())
            {
                if (res.PaymentUrl.Length == 0 && el.ValueKind == JsonValueKind.String)
                {
                    var str = el.GetString() ?? "";
                    if (str.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        str.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        res.PaymentUrl = str;
                    }
                }
                if (res.TransactionId == null)
                {
                    long n = 0;
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out n) && n > 0)
                        res.TransactionId = n;
                    else if (el.ValueKind == JsonValueKind.String && long.TryParse(el.GetString(), out n) && n > 0)
                        res.TransactionId = n;
                }
            }
        }
        return res;
    }

    public sealed class VerifyResult
    {
        public bool Verified;
        public string? Error;
    }

    /// <summary>Verify an X-Webhook-Signature (t=..,v1=..): HMAC-SHA256 over t.rawBody, 300s window.</summary>
    public VerifyResult VerifyWebhook(string rawBody, string signatureHeader, string webhookSecret)
    {
        var parts = new Dictionary<string, string>();
        foreach (var chunk in (signatureHeader ?? "").Split(','))
        {
            var i = chunk.IndexOf('=');
            if (i > 0) parts[chunk.Substring(0, i).Trim()] = chunk.Substring(i + 1).Trim();
        }
        if (!parts.ContainsKey("t") || !parts.ContainsKey("v1"))
            return new VerifyResult { Verified = false, Error = "missing t or v1" };
        if (!long.TryParse(parts["t"], out var ts))
            return new VerifyResult { Verified = false, Error = "bad timestamp" };
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts) > 300)
            return new VerifyResult { Verified = false, Error = "timestamp expired (>300s)" };

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(webhookSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(parts["t"] + "." + rawBody));
        var expected = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        var ok = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts["v1"]));
        return new VerifyResult { Verified = ok, Error = ok ? null : "invalid HMAC signature" };
    }
}
