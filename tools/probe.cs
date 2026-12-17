#:project ../src/Wlcm.Client/Wlcm.Client.csproj
#:property PublishAot=false

// Sandbox probe (throwaway spike). Finds: signature separator, path prefixes, query
// canonicalization, created_at format and order status amount unit.
// Keys come from WLCM_API_KEY / WLCM_API_SECRET. Headers, secret and signature are never printed.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Wlcm;

var environment = WlcmEnvironment.Sandbox;
var yesProduction = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--environment" when i + 1 < args.Length:
            if (!Enum.TryParse(args[++i], ignoreCase: true, out environment))
            {
                return Fail("--environment must be sandbox or production.");
            }

            break;
        case "--yes-production":
            yesProduction = true;
            break;
        default:
            return Fail($"Unknown or incomplete argument: {args[i]}\nUsage: dotnet run tools/probe.cs -- [--environment sandbox|production] [--yes-production]");
    }
}

var apiKey = Environment.GetEnvironmentVariable("WLCM_API_KEY");
var apiSecret = Environment.GetEnvironmentVariable("WLCM_API_SECRET");
if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
{
    return Fail("WLCM_API_KEY and WLCM_API_SECRET environment variables are required.");
}

if (environment == WlcmEnvironment.Production && !yesProduction)
{
    return Fail("The probe creates orders. Production needs --yes-production.");
}

using var http = new HttpClient
{
    BaseAddress = WlcmEnvironments.DefaultBaseAddress(environment),
    Timeout = TimeSpan.FromSeconds(30),
};

var summary = new List<(string Step, string Variant, string Path, string Status)>();
var seps = new (string Name, string Value)[] { ("LF", "\n"), ("backslash-n", "\\n") };

// ---- Step 1: find the working (path, separator) pair ----
Console.WriteLine("== Step 1: identity endpoint x separator ==");
string? workingSep = null;
string? workingSepName = null;
foreach (var path in new[] { "/api/v1/integrations/me", "/api/v1/partners/me", "/partners/me" })
{
    foreach (var (name, value) in seps)
    {
        var (status, _) = await SendAsync("GET", path, null, path, value);
        summary.Add(("1", name, path, status.ToString(CultureInfo.InvariantCulture)));
        if (status is >= 200 and < 300)
        {
            workingSep = value;
            workingSepName = name;
            break;
        }
    }

    if (workingSep is not null)
    {
        break;
    }
}

if (workingSep is null)
{
    PrintSummary();
    return Fail("Step 1: no 2xx for any path/separator pair. Stopping.");
}

Console.WriteLine($"-> working separator: {workingSepName}");
var sep = workingSep;

// ---- Step 2: query canonicalization ----
Console.WriteLine("== Step 2: query canonicalization ==");
const string sentQuery = "payment_id=1&external_id=probe";
var sortedQuery = SortedQuery([("payment_id", "1"), ("external_id", "probe")]);
foreach (var path in new[] { "/api/v1/fiscalization", "/fiscalization" })
{
    var (sStatus, _) = await SendAsync("GET", path + "?" + sentQuery, null, path + "?" + sortedQuery, sep);
    summary.Add(("2", "sorted", path, sStatus.ToString(CultureInfo.InvariantCulture)));
    var (aStatus, _) = await SendAsync("GET", path + "?" + sentQuery, null, path + "?" + sentQuery, sep);
    summary.Add(("2", "as-sent", path, aStatus.ToString(CultureInfo.InvariantCulture)));
}

// ---- Step 3: split ----
Console.WriteLine("== Step 3: payments split ==");
foreach (var path in new[] { "/api/v1/payments/1/split", "/payments/1/split" })
{
    var (status, _) = await SendAsync("GET", path, null, path, sep);
    summary.Add(("3", "-", path, status.ToString(CultureInfo.InvariantCulture)));
}

// ---- Step 4: order lifecycle ----
Console.WriteLine("== Step 4: order lifecycle ==");
const string integrations = "/api/v1/integrations";
var orderExternalId = $"probe-{Now()}";
var orderBody = $$"""{"external_id": "{{orderExternalId}}", "amount": 50000, "return_url": "https://example.com/return", "description": "probe"}""";
var (createStatus, createJson) = await SendAsync("POST", $"{integrations}/orders", orderBody, $"{integrations}/orders", sep);
summary.Add(("4", "create", $"{integrations}/orders", createStatus.ToString(CultureInfo.InvariantCulture)));
var orderId = FindId(createJson);
if (orderId is null)
{
    Console.WriteLine("-> no order id found in the create response; skipping status/link/cancel.");
}
else
{
    var statusPath = $"{integrations}/orders/{orderId}/status";
    var (st, _) = await SendAsync("GET", statusPath, null, statusPath, sep);
    summary.Add(("4", "status", statusPath, st.ToString(CultureInfo.InvariantCulture)));

    var linkBody = $$"""{"order_id": {{orderId}}, "payment_provider": "click", "return_url": "https://example.com/return"}""";
    var (lk, _) = await SendAsync("POST", $"{integrations}/generate/link", linkBody, $"{integrations}/generate/link", sep);
    summary.Add(("4", "link", $"{integrations}/generate/link", lk.ToString(CultureInfo.InvariantCulture)));

    var cancelPath = $"{integrations}/orders/{orderId}/cancel";
    var (cn, _) = await SendAsync("POST", cancelPath, "", cancelPath, sep);
    summary.Add(("4", "cancel", cancelPath, cn.ToString(CultureInfo.InvariantCulture)));
}

// ---- Step 5: checkout, both prefixes ----
Console.WriteLine("== Step 5: checkout ==");
foreach (var prefix in new[] { "/api/v1/integrations", "/integrations" })
{
    var body = $$"""{"external_id": "probe-c-{{Now()}}", "amount": 50000, "payment_provider": "click", "return_url": "https://example.com/return"}""";
    var (status, json) = await SendAsync("POST", $"{prefix}/checkout", body, $"{prefix}/checkout", sep);
    summary.Add(("5", "checkout", $"{prefix}/checkout", status.ToString(CultureInfo.InvariantCulture)));
    var id = FindId(json);
    if (id is not null)
    {
        var cancelPath = $"{prefix}/orders/{id}/cancel";
        var (cn, _) = await SendAsync("POST", cancelPath, "", cancelPath, sep);
        summary.Add(("5", "cancel", cancelPath, cn.ToString(CultureInfo.InvariantCulture)));
    }
}

// ---- Step 6: duplicate external_id ----
Console.WriteLine("== Step 6: duplicate external_id ==");
var (dupStatus, dupJson) = await SendAsync("POST", $"{integrations}/orders", orderBody, $"{integrations}/orders", sep);
summary.Add(("6", "duplicate", $"{integrations}/orders", dupStatus.ToString(CultureInfo.InvariantCulture)));
var dupId = FindId(dupJson);
if (dupId is not null && dupId != orderId)
{
    var cancelPath = $"{integrations}/orders/{dupId}/cancel";
    var (cn, _) = await SendAsync("POST", cancelPath, "", cancelPath, sep);
    summary.Add(("6", "cancel", cancelPath, cn.ToString(CultureInfo.InvariantCulture)));
}

PrintSummary();
return 0;

// ---------------- helpers ----------------

void PrintSummary()
{
    Console.WriteLine();
    Console.WriteLine("== Summary (paste this back) ==");
    Console.WriteLine($"environment: {environment}");
    Console.WriteLine($"{"step",-5}{"variant",-14}{"status",-8}path");
    foreach (var row in summary)
    {
        Console.WriteLine($"{row.Step,-5}{row.Variant,-14}{row.Status,-8}{row.Path}");
    }
}

// pathAndQuery is what is requested; canonical is what is signed (without the base address).
async Task<(int Status, string Body)> SendAsync(string method, string pathAndQuery, string? body, string canonical, string separator)
{
    var bodyBytes = body is null ? [] : Encoding.UTF8.GetBytes(body);
    var timestamp = Now();
    var signature = Sign(method, canonical, timestamp, bodyBytes, separator);

    using var request = new HttpRequestMessage(new HttpMethod(method), pathAndQuery);
    request.Headers.TryAddWithoutValidation("X-API-Key", apiKey);
    request.Headers.TryAddWithoutValidation("X-Timestamp", timestamp);
    request.Headers.TryAddWithoutValidation("X-Signature", signature);
    if (body is not null)
    {
        var content = new ByteArrayContent(bodyBytes);
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        request.Content = content;
    }

    Console.WriteLine();
    Console.WriteLine($"{method} {pathAndQuery}");
    try
    {
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var status = (int)response.StatusCode;
        Console.WriteLine($"  -> {status}");
        Console.WriteLine("  " + (text.Length > 4000 ? text[..4000] + "...(truncated)" : text));
        return (status, text);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        Console.WriteLine($"  -> network error: {ex.GetType().Name}");
        return (0, "");
    }
}

string Sign(string method, string canonicalPath, string timestamp, byte[] bodyBytes, string separator)
{
    var bodyHash = Convert.ToHexStringLower(SHA256.HashData(bodyBytes));
    var message = string.Join(separator, method, canonicalPath, timestamp, bodyHash);
    return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(apiSecret!), Encoding.UTF8.GetBytes(message)));
}

static string Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

// Python urllib.parse.urlencode(sorted(params)): ordinal sort by key then value, quote_plus over UTF-8.
static string SortedQuery(IEnumerable<(string Key, string Value)> pairs) =>
    string.Join("&", pairs
        .OrderBy(p => p.Key, StringComparer.Ordinal)
        .ThenBy(p => p.Value, StringComparer.Ordinal)
        .Select(p => Encode(p.Key) + "=" + Encode(p.Value)));

static string Encode(string value)
{
    var sb = new StringBuilder();
    foreach (var b in Encoding.UTF8.GetBytes(value))
    {
        var c = (char)b;
        if (b < 128 && (char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or '~'))
        {
            sb.Append(c);
        }
        else if (c == ' ')
        {
            sb.Append('+');
        }
        else
        {
            sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
    }

    return sb.ToString();
}

// Looks for an order id in the response: root id/order_id, or the same under data/order.
static string? FindId(string json)
{
    try
    {
        using var doc = JsonDocument.Parse(json);
        return FindIdIn(doc.RootElement) ?? Nested(doc.RootElement, "data") ?? Nested(doc.RootElement, "order");
    }
    catch (JsonException)
    {
        return null;
    }
}

static string? Nested(JsonElement root, string name) =>
    root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var inner) ? FindIdIn(inner) : null;

static string? FindIdIn(JsonElement element)
{
    if (element.ValueKind != JsonValueKind.Object)
    {
        return null;
    }

    foreach (var key in new[] { "id", "order_id" })
    {
        if (element.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.Number or JsonValueKind.String)
        {
            return v.ToString();
        }
    }

    return null;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
