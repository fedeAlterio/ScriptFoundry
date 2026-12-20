public sealed class PricingService
{
    public Task<int> CalculateAsync(int value)
    {
        return Task.FromResult(value * 3);
    }
}
