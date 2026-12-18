namespace RideSharing.Domain.Interfaces
{
    public record TariffRates(decimal BaseRatePerKm, decimal PerMinuteRate, string SourceInfo);

    public interface IRateProvider
    {
        TariffRates GetRates();
    }
}