using System;
using System.IO;
using System.Text.Json;
using RideSharing.Domain.Interfaces;

namespace RideSharing.Infrastructure.External
{
    public class JsonFileRateProvider : IRateProvider
    {
        private readonly string _filePath;
        private static readonly TariffRates DefaultFallback = new(14.5m, 2.2m, "Fallback Default Tariff (2026-12)");

        public JsonFileRateProvider(string filePath)
        {
            _filePath = filePath;
        }

        public TariffRates GetRates()
        {
            try
            {
                if (!File.Exists(_filePath)) return DefaultFallback;
                string json = File.ReadAllText(_filePath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                decimal perKm = root.GetProperty("baseRatePerKm").GetDecimal();
                decimal perMin = root.GetProperty("perMinuteRate").GetDecimal();
                string source = root.TryGetProperty("source", out var s) ? s.GetString() ?? "External JSON" : "External JSON";

                if (perKm <= 0 || perMin <= 0) return DefaultFallback;
                return new TariffRates(perKm, perMin, source);
            }
            catch
            {
                // Bozuk JSON veya erişim hatasında uygulama çökmez, fallback döner
                return DefaultFallback;
            }
        }
    }
}