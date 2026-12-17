using Wlcm;
using Wlcm.AspNetCore;
using Wlcm.Example;
using Wlcm.Orders;
using Wlcm.Subscriptions;

var builder = WebApplication.CreateBuilder(args);

// Keys come from user-secrets or environment variables, never from appsettings.json:
//   dotnet user-secrets set "Wlcm:ApiKey" "..." --project samples/Wlcm.Example
// A configuration reload rotates the key without a restart.
builder.Services.AddWlcm(builder.Configuration.GetSection("Wlcm"));
builder.Services.AddSingleton<InMemoryWebhookHandler>();

var app = builder.Build();

// Writes get no request-abort token: if the caller disconnects mid-call, a cancelled write has an unknown outcome.
app.MapPost("/orders", async (CreateOrderInput input, HttpContext http, IWlcmClient wlcm) =>
{
    var returnUrl = new Uri($"{http.Request.Scheme}://{http.Request.Host}/");
    var order = await wlcm.Orders.CreateAsync(
        new CreateOrderRequest(input.ExternalId, UzsAmount.FromSom(input.AmountSom), returnUrl, $"Order {input.ExternalId}"));
    var link = await wlcm.Orders.GenerateLinkAsync(order.OrderId, new WlcmProvider(input.Provider), returnUrl);
    return Results.Ok(new OrderOutput(order.OrderId, order.Status?.Value, link.CheckoutUrl));
});

app.MapPost("/subscriptions", async (CreateSubscriptionInput input, IWlcmClient wlcm) =>
{
    var subscription = await wlcm.Subscriptions.CreateAsync(
        new CreateSubscriptionRequest(input.ExternalOrderId, input.ExternalUserId, UzsAmount.FromSom(input.AmountSom)));
    return Results.Ok(new SubscriptionOutput(subscription.Id, subscription.Status.Value));
});

app.MapPost("/subscriptions/{id:long}/activate", async (long id, IWlcmClient wlcm) =>
{
    var subscription = await wlcm.Subscriptions.ActivateAsync(id);
    return Results.Ok(new SubscriptionOutput(subscription.Id, subscription.Status.Value));
});

app.MapPost("/subscriptions/{id:long}/charge", async (long id, ChargeInput input, IWlcmClient wlcm) =>
{
    var charge = await wlcm.Subscriptions.ChargeAsync(
        id,
        new ChargeRequest(UzsAmount.FromSom(input.AmountSom), input.CardId, input.ExternalOrderId));

    // A 2xx answer is not always a success. Succeeded: paid. IsDeclined: declined (for example insufficient funds),
    // retry later with a NEW ExternalOrderId. Neither (pending or unknown): not final yet; wait for the webhook or
    // Subscriptions.GetAsync and never retry with a new id meanwhile. The same id never charges again.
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

    internal sealed record OrderOutput(long OrderId, string? Status, Uri CheckoutUrl);

    internal sealed record CreateSubscriptionInput(string ExternalOrderId, string ExternalUserId, long AmountSom);

    internal sealed record SubscriptionOutput(long Id, string Status);

    internal sealed record ChargeInput(string CardId, string ExternalOrderId, long AmountSom);

    internal sealed record ChargeOutput(long PaymentId, string Status, bool Succeeded, string? ErrorCode);
}
