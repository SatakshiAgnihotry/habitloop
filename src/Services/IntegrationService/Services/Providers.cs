using HabitLoop.IntegrationService.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Partners;

namespace HabitLoop.IntegrationService.Services;

/// <summary>The partners HabitLoop supports, and their webhook secrets (from config / Secrets Manager).</summary>
public sealed class ProviderRegistry(IConfiguration configuration)
{
    public static readonly PartnerProvider MockWearable = new(
        PartnerProviders.MockWearable,
        "Mock Wearable",
        "Simulated fitness band",
        PartnerProviders.MockWearableActivityTypes,
        "mw-",
        "MockWearable");

    public IReadOnlyList<PartnerProvider> All { get; } = [MockWearable];

    public PartnerProvider? Find(string key) =>
        All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    public PartnerProvider Get(string key) => Find(key) ?? throw new NotFoundException($"Unknown provider '{key}'.");

    /// <summary>The HMAC secret, e.g. <c>Webhooks:MockWearable:Secret</c> (env <c>Webhooks__MockWearable__Secret</c>).</summary>
    public string GetSecret(PartnerProvider provider) =>
        configuration.GetValue<string>($"Webhooks:{provider.ConfigSection}:Secret") ?? string.Empty;
}
