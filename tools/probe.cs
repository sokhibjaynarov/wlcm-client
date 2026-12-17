#:project ../src/Wlcm.Client/Wlcm.Client.csproj
#:property PublishAot=false

// Sandbox probe (throwaway spike). Finds: signature separator, path prefixes, query
// canonicalization, created_at format and order status amount unit.
// Keys come from WLCM_API_KEY / WLCM_API_SECRET. Headers, secret and signature are never printed.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wlcm;

var environment = WlcmEnvironment.Sandbox;
var yesProduction = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--environment" when i + 1 < args.Length:
            // By name only: Enum.TryParse would read "1" or "sandbox,production" as production.
            if (!WlcmEnvironments.TryParse(args[++i], out environment))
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

// No redirects: the key and the signature must not follow one to another address.
using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
{
    BaseAddress = WlcmEnvironments.DefaultBaseAddress(environment),
    Timeout = TimeSpan.FromSeconds(30),
};

var summary = new List<(string Step, string Variant, string Path, string Status)>();
var seps = new (string Name, string Value)[] { ("LF", "\n"), ("backslash-n", "\\n") };

// ---- Step 1: identity endpoint x BOTH separators on every path (R5) ----
Console.WriteLine("== Step 1: identity endpoint x separator ==");
var decisions = new List<string>();
var step1 = new Dictionary<string, int[]>();
foreach (var path in new[] { "/api/v1/integrations/me", "/api/v1/partners/me", "/partners/me" })
{
    var results = new int[seps.Length];
    for (var k = 0; k < seps.Length; k++)
    {
        var (status, _) = await SendAsync("GET", path, null, path, seps[k].Value);
        results[k] = status;
        summary.Add(("1", seps[k].Name, path, status.ToString(CultureInfo.InvariantCulture)));
    }

    step1[path] = results;
}

var sepIndex = -1;
foreach (var (path, r) in step1)
{
    var decided = DecideIndex(r);
    if (decided >= 0)
    {
        sepIndex = decided;
        decisions.Add($"DECIDED: {seps[sepIndex].Name} on {path}");
        break;
    }
}

var ambiguous = false;
if (sepIndex < 0)
{
    if (!step1.Values.Any(r => r.Any(s => s is >= 200 and < 300)))
    {
        PrintSummary();
        return Fail("Step 1: no 2xx for any path/separator pair. Stopping.");
    }

    ambiguous = step1.Values.Any(r => r.All(s => s is >= 200 and < 300));
    decisions.Add(ambiguous
        ? "AMBIGUOUS: server did not reject the wrong separator"
        : "UNDECIDED: step 1 gave 2xx for one variant but no 401/403 for the other");
    sepIndex = 0;
}

// LF until decided; marked clearly if it stays undecided.
var sep = seps[sepIndex].Value;
Console.WriteLine("-> " + decisions[^1]);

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
string orderExternalId = "";
string orderBody = "";
string? orderId = null;
JsonNode? orderIdNode = null;

string NewOrderBody(string externalId) => new JsonObject
{
    ["external_id"] = externalId,
    ["amount"] = 50000,
    ["return_url"] = "https://example.com/return",
    ["description"] = "probe",
}.ToJsonString();

if (ambiguous)
{
    var created = new List<(int Index, int Status, string? Id, JsonNode? Node, string ExternalId)>();
    for (var k = 0; k < seps.Length; k++)
    {
        var externalId = $"probe-{Now()}-{k}";
        var (status, json) = await SendAsync("POST", $"{integrations}/orders", NewOrderBody(externalId), $"{integrations}/orders", seps[k].Value);
        summary.Add(("4", "create-" + seps[k].Name, $"{integrations}/orders", status.ToString(CultureInfo.InvariantCulture)));
        var (id, node) = FindId(json);
        created.Add((k, status, id, node, externalId));
    }

    var decided = DecideIndex(created.Select(c => c.Status).ToArray());
    if (decided >= 0)
    {
        sepIndex = decided;
        sep = seps[sepIndex].Value;
        decisions.Add($"DECIDED: {seps[sepIndex].Name} on {integrations}/orders");
    }
    else
    {
        decisions.Add("UNDECIDED: still undecided after step 4, continuing with LF");
    }

    Console.WriteLine("-> " + decisions[^1]);
    foreach (var c in created)
    {
        if (c.Index == sepIndex && c.Id is not null)
        {
            (orderId, orderIdNode, orderExternalId) = (c.Id, c.Node, c.ExternalId);
            orderBody = NewOrderBody(c.ExternalId);
        }
        else if (c.Id is not null)
        {
            var extra = $"{integrations}/orders/{c.Id}/cancel";
            var (cn, _) = await SendAsync("POST", extra, "", extra, seps[c.Index].Value);
            summary.Add(("4", "cancel-extra", extra, cn.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
else
{
    orderExternalId = $"probe-{Now()}";
    orderBody = NewOrderBody(orderExternalId);
    var (createStatus, createJson) = await SendAsync("POST", $"{integrations}/orders", orderBody, $"{integrations}/orders", sep);
    summary.Add(("4", "create", $"{integrations}/orders", createStatus.ToString(CultureInfo.InvariantCulture)));
    (orderId, orderIdNode) = FindId(createJson);
}

if (orderId is null || orderIdNode is null)
{
    Console.WriteLine("-> no order id found for the order; skipping status/link/cancel.");
}
else
{
    var statusPath = $"{integrations}/orders/{orderId}/status";
    var (st, _) = await SendAsync("GET", statusPath, null, statusPath, sep);
    summary.Add(("4", "status", statusPath, st.ToString(CultureInfo.InvariantCulture)));

    var linkBody = new JsonObject
    {
        ["order_id"] = orderIdNode.DeepClone(),
        ["payment_provider"] = "click",
        ["return_url"] = "https://example.com/return",
    }.ToJsonString();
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
    var body = new JsonObject
    {
        ["external_id"] = $"probe-c-{Now()}",
        ["amount"] = 50000,
        ["payment_provider"] = "click",
        ["return_url"] = "https://example.com/return",
    }.ToJsonString();
    var (status, json) = await SendAsync("POST", $"{prefix}/checkout", body, $"{prefix}/checkout", sep);
    summary.Add(("5", "checkout", $"{prefix}/checkout", status.ToString(CultureInfo.InvariantCulture)));
    var (id, _) = FindId(json);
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
var (dupId, _) = FindId(dupJson);
if (orderId is not null && dupId is not null && dupId != orderId)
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
    foreach (var d in decisions)
    {
        Console.WriteLine(d);
    }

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

// A variant is decided when exactly one separator got 2xx and the other 401/403.
static int DecideIndex(int[] statuses)
{
    if (statuses.Length != 2)
    {
        return -1;
    }

    static bool Ok(int s) => s is >= 200 and < 300;
    static bool Denied(int s) => s is 401 or 403;
    if (Ok(statuses[0]) && Denied(statuses[1]))
    {
        return 0;
    }

    return Ok(statuses[1]) && Denied(statuses[0]) ? 1 : -1;
}

// Looks for an order id (root, data or order; id or order_id). Keeps the JSON kind (number or string).
static (string? Text, JsonNode? Node) FindId(string json)
{
    try
    {
        var root = JsonNode.Parse(json);
        return FindIdIn(root) is { } a ? a : FindIdIn(root?["data"]) is { } b ? b : FindIdIn(root?["order"]) ?? (null, null);
    }
    catch (JsonException)
    {
        return (null, null);
    }
}

static (string? Text, JsonNode? Node)? FindIdIn(JsonNode? node)
{
    if (node is not JsonObject obj)
    {
        return null;
    }

    foreach (var key in new[] { "id", "order_id" })
    {
        if (obj[key] is JsonValue v && v.GetValueKind() is JsonValueKind.Number or JsonValueKind.String)
        {
            return (v.ToString(), v.DeepClone());
        }
    }

    return null;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
