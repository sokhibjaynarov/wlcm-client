using Wlcm;
using Wlcm.AspNetCore;
using Wlcm.Example;
using Wlcm.Orders;
using Wlcm.Subscriptions;

var builder = WebApplication.CreateBuilder(args);

// Keys come from user-secrets or environment variables, never from appsettings.json:
//   dotnet user-secrets set "Wlcm:ApiKey" "..." --project samples/Wlcm.Example
builder.Services.AddWlcm(options => builder.Configuration.GetSection("Wlcm").Bind(options));
builder.Services.AddSingleton<InMemoryWebhookHandler>();

var app = builder.Build();

app.MapPost("/orders", async (CreateOrderInput input, HttpContext http, IWlcmClient wlcm, CancellationToken ct) =>
{
    var returnUrl = new Uri($"{http.Request.Scheme}://{http.Request.Host}/");
    var order = await wlcm.Orders.CreateAsync(
        new CreateOrderRequest(input.ExternalId, UzsAmount.FromSom(input.AmountSom), returnUrl, $"Order {input.ExternalId}"),
        ct);
    var link = await wlcm.Orders.GenerateLinkAsync(order.OrderId, new WlcmProvider(input.Provider), returnUrl, ct);
    return Results.Ok(new OrderOutput(order.OrderId, order.Status.Value, link.CheckoutUrl));
});

app.MapPost("/subscriptions", async (CreateSubscriptionInput input, IWlcmClient wlcm, CancellationToken ct) =>
{
    var subscription = await wlcm.Subscriptions.CreateAsync(
        new CreateSubscriptionRequest(input.ExternalOrderId, input.ExternalUserId, UzsAmount.FromSom(input.AmountSom)),
        ct);
    return Results.Ok(new SubscriptionOutput(subscription.Id, subscription.Status.Value));
});

app.MapPost("/subscriptions/{id:long}/activate", async (long id, IWlcmClient wlcm, CancellationToken ct) =>
{
    var subscription = await wlcm.Subscriptions.ActivateAsync(id, ct);
    return Results.Ok(new SubscriptionOutput(subscription.Id, subscription.Status.Value));
});

app.MapPost("/subscriptions/{id:long}/charge", async (long id, ChargeInput input, IWlcmClient wlcm, CancellationToken ct) =>
{
    var charge = await wlcm.Subscriptions.ChargeAsync(
        id,
        new ChargeRequest(UzsAmount.FromSom(input.AmountSom), input.CardId, input.ExternalOrderId),
        ct);

    // A 2xx answer can still carry status "failed" (for example insufficient funds): check Succeeded.
    return Results.Ok(new ChargeOutput(charge.PaymentId, charge.Status.Value, charge.Succeeded, charge.ErrorCode));
});

// The secret is read on every request, so a rotated key applies without a restart.
app.MapWlcmWebhook<InMemoryWebhookHandler>(
    "/webhooks/wlcm",
    sp => sp.GetRequiredService<IConfiguration>()["Wlcm:WebhookSecret"] ?? string.Empty);

app.MapGet("/webhooks/received", (InMemoryWebhookHandler handler) => Results.Ok(handler.Snapshot()));

app.Run();

/// <summary>Entry point, public so the tests can host the app.</summary>
public partial class Program;

namespace Wlcm.Example
{
    internal sealed record CreateOrderInput(string ExternalId, long AmountSom, string Provider);

    internal sealed record OrderOutput(long OrderId, string Status, Uri CheckoutUrl);

    internal sealed record CreateSubscriptionInput(string ExternalOrderId, string ExternalUserId, long AmountSom);

    internal sealed record SubscriptionOutput(long Id, string Status);

    internal sealed record ChargeInput(string CardId, string ExternalOrderId, long AmountSom);

    internal sealed record ChargeOutput(long PaymentId, string Status, bool Succeeded, string? ErrorCode);
}
