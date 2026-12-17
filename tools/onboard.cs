#:project ../src/Wlcm.Client/Wlcm.Client.csproj
#:property PublishAot=false

using System.Net;
using System.Text;
using Wlcm;
using Wlcm.Onboarding;

var environment = WlcmEnvironment.Sandbox;
var yesProduction = false;
string? name = null;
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
        case "--name" when i + 1 < args.Length:
            name = args[++i];
            break;
        default:
            return Fail($"Unknown or incomplete argument: {args[i]}\nUsage: dotnet run tools/onboard.cs -- [--environment sandbox|production] [--yes-production] --name <name>");
    }
}

if (string.IsNullOrWhiteSpace(name))
{
    return Fail("--name <name> is required.");
}

if (environment == WlcmEnvironment.Production && !yesProduction)
{
    return Fail("An onboarding token works once. Production needs --yes-production.");
}

var token = Environment.GetEnvironmentVariable("WLCM_ONBOARDING_TOKEN");
if (string.IsNullOrWhiteSpace(token))
{
    token = ReadSecret("Onboarding token (hidden): ");
    if (string.IsNullOrWhiteSpace(token))
    {
        return Fail("No token given.");
    }
}

// No redirects: the token travels in the query string and must not follow one to another address.
using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
{
    BaseAddress = WlcmEnvironments.DefaultBaseAddress(environment),
    Timeout = TimeSpan.FromSeconds(30),
};
var client = new WlcmOnboardingClient(http);

try
{
    var path = await client.ResolvePathAsync(token);
    Console.WriteLine($"Token is valid. Onboarding path: {path}");
    Console.Write("Davom etamizmi? token bir marta ishlatiladi [y/N] ");
    if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("Bekor qilindi.");
        return 1;
    }

    var result = await client.RegisterAsync(token, name, path);
    Console.WriteLine();
    Console.WriteLine($"id:         {result.Id?.ToString() ?? "(javobda yo'q)"}");
    Console.WriteLine($"name:       {result.Name}");
    Console.WriteLine($"api_key:    {result.Credentials.ApiKey}");
    Console.WriteLine($"api_secret: {result.Credentials.ApiSecret}");
    Console.WriteLine();
    Console.WriteLine("api_secret faqat hozir ko'rinadi. Parol menejeriga saqlang; sample uchun:");
    Console.WriteLine("  dotnet user-secrets set Wlcm:ApiSecret <api_secret> --project samples/Wlcm.Example");
    return 0;
}
catch (WlcmApiException ex) when (ex.ErrorCode == "ip_not_allowed")
{
    return Fail($"{ex.Message}\nBu IP whitelist'da emas: whitelisted serverdan ishga tushiring.");
}
catch (WlcmApiException ex)
{
    var hint = ex.OutcomeUnknown ? "\nNatija noma'lum: so'rov bajarilgan bo'lishi mumkin, WLCM'dan tekshiring." : "";
    return Fail(ex.Message + hint);
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static string ReadSecret(string prompt)
{
    Console.Error.Write(prompt);
    if (Console.IsInputRedirected)
    {
        return Console.ReadLine() ?? "";
    }

    var buffer = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.Error.WriteLine();
            return buffer.ToString();
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (buffer.Length > 0)
            {
                buffer.Length--;
            }
        }
        else if (!char.IsControl(key.KeyChar))
        {
            buffer.Append(key.KeyChar);
        }
    }
}
