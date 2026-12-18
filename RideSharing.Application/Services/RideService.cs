using System;
using System.Collections.Generic;
using System.Linq;
using RideSharing.Domain.Entities;
using RideSharing.Domain.Exceptions;
using RideSharing.Domain.Interfaces;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Application.Services
{
    public class RideService
    {
        private readonly List<Driver> _drivers = new();
        private readonly List<Passenger> _passengers = new();
        private readonly List<RideRequest> _requests = new();
        private readonly List<OperationLog> _logs = new();
        private readonly IRateProvider _rateProvider;

        public IReadOnlyList<Driver> Drivers => _drivers.AsReadOnly();
        public IReadOnlyList<Passenger> Passengers => _passengers.AsReadOnly();
        public IReadOnlyList<RideRequest> Requests => _requests.AsReadOnly();
        public IReadOnlyList<OperationLog> Logs => _logs.AsReadOnly();

        public RideService(IRateProvider rateProvider)
        {
            _rateProvider = rateProvider ?? throw new ArgumentNullException(nameof(rateProvider));
        }

        public void RegisterDriver(Driver driver)
        {
            if (driver is null) throw new ArgumentNullException(nameof(driver));
            if (_drivers.Any(d => d.DriverId == driver.DriverId))
                throw new InvalidOperationException($"Sürücü zaten kayıtlı: {driver.DriverId}");

            _drivers.Add(driver);
            AddLog("REGISTER_DRIVER", driver.DriverId, new Money(0), "Available");
        }

        public void RegisterPassenger(Passenger passenger)
        {
            if (passenger is null) throw new ArgumentNullException(nameof(passenger));
            if (_passengers.Any(p => p.PassengerId == passenger.PassengerId))
                throw new InvalidOperationException($"Yolcu zaten kayıtlı: {passenger.PassengerId}");

            _passengers.Add(passenger);
            AddLog("REGISTER_PASSENGER", passenger.PassengerId, new Money(0), "Registered");
        }

        public RideRequest CreateRideRequest(Passenger passenger, Location pickup, Location dropoff, string category = "Standard", DateTime? requestTime = null)
        {
            if (passenger is null) throw new ArgumentNullException(nameof(passenger));
            string reqId = $"REQ-{_requests.Count + 101}";

            RideRequest request = category.Trim().ToLowerInvariant() switch
            {
                "vip" => new VipRideRequest(reqId, passenger, pickup, dropoff, requestTime),
                "shared" => new SharedRideRequest(reqId, passenger, pickup, dropoff, requestTime),
                _ => new StandardRideRequest(reqId, passenger, pickup, dropoff, requestTime)
            };

            var rates = _rateProvider.GetRates();
            // Polimorfik çağrı (if/else dallanması yok!)
            request.CalculateFare(rates.BaseRatePerKm, rates.PerMinuteRate);

            _requests.Add(request);
            AddLog("CREATE_REQUEST", request.RequestId, request.EstimatedFare, request.Status.ToString());
            return request;
        }

        // STAGE 2 ALGORİTMASI: En yakın müsait sürücüyü bulma
        public Driver? FindNearestAvailableDriver(Location pickupLocation)
        {
            Driver? nearest = null;
            double minDistance = double.MaxValue;

            foreach (var driver in _drivers)
            {
                if (!driver.IsAvailable) continue;
                double dist = driver.CurrentLocation.DistanceTo(pickupLocation);
                if (dist < minDistance)
                {
                    minDistance = dist;
                    nearest = driver;
                }
            }
            return nearest;
        }

        public Driver AssignNearestDriver(string requestId)
        {
            var request = GetRequestById(requestId);
            var nearest = FindNearestAvailableDriver(request.PickupLocation)
                ?? throw new DriverUnavailableException("Müsait sürücü bulunamadı.");

            request.AssignDriver(nearest);
            AddLog("ASSIGN_DRIVER", request.RequestId, request.EstimatedFare, $"{request.Status} ({nearest.DriverId})");
            return nearest;
        }

        // STAGE 3 ALGORİTMASI: Priority + Greedy Bekleme Süresi Optimizasyonlu Toplu Eşleştirme
        public int OptimizeAndAllocatePendingRides()
        {
            var pendingSorted = _requests
                .Where(r => r.Status == RideStatus.Pending)
                .OrderByDescending(r => r.PriorityWeight) // Önce VIP, sonra Standard, sonra Shared
                .ThenBy(r => r.RequestTime)               // Aynı öncelikte ilk bekleyen önce
                .ToList();

            int matchedCount = 0;
            foreach (var req in pendingSorted)
            {
                var bestDriver = FindNearestAvailableDriver(req.PickupLocation);
                if (bestDriver is null) break;

                req.AssignDriver(bestDriver);
                AddLog("OPTIMIZED_ASSIGN", req.RequestId, req.EstimatedFare, $"Assigned->{bestDriver.DriverId}");
                matchedCount++;
            }
            return matchedCount;
        }

        public void CompleteRide(string requestId, double rating = 5.0)
        {
            var request = GetRequestById(requestId);
            request.CompleteRide(rating);
            request.Requester.UpdateRating(rating);
            AddLog("COMPLETE_RIDE", request.RequestId, request.EstimatedFare, request.Status.ToString());
        }

        public void CancelRide(string requestId)
        {
            var request = GetRequestById(requestId);
            request.CancelRide();
            AddLog("CANCEL_RIDE", request.RequestId, new Money(0), request.Status.ToString());
        }

        // STAGE 2 ALGORİTMASI: Tamamlanan yolculukları puan veya mesafeye göre sıralama
        public List<RideRequest> SortCompletedRides(string sortBy = "distance")
        {
            var completed = _requests.Where(r => r.Status == RideStatus.Completed).ToList();
            return sortBy.Trim().ToLowerInvariant() switch
            {
                "rating" => completed.OrderByDescending(r => r.RideRating ?? 0).ToList(),
                _ => completed.OrderByDescending(r => r.DistanceKm).ToList()
            };
        }

        // STAGE 2 ALGORİTMASI: En az 3 boyutlu arama & filtreleme
        public List<RideRequest> SearchRequests(
            DateTime? startDate = null,
            DateTime? endDate = null,
            string? categoryOrStatus = null,
            decimal? minFare = null,
            decimal? maxFare = null)
        {
            if (startDate.HasValue && endDate.HasValue && startDate > endDate)
                throw new ArgumentException("Başlangıç tarihi bitiş tarihinden büyük olamaz.");
            if (minFare.HasValue && maxFare.HasValue && minFare > maxFare)
                throw new ArgumentException("Minimum tutar maksimum tutardan büyük olamaz.");

            var results = new List<RideRequest>();
            foreach (var r in _requests)
            {
                if (startDate.HasValue && r.RequestTime < startDate.Value) continue;
                if (endDate.HasValue && r.RequestTime > endDate.Value) continue;

                if (!string.IsNullOrWhiteSpace(categoryOrStatus))
                {
                    string q = categoryOrStatus.Trim();
                    bool matchCategory = r.RideCategory.Equals(q, StringComparison.OrdinalIgnoreCase);
                    bool matchStatus = r.Status.ToString().Equals(q, StringComparison.OrdinalIgnoreCase);
                    if (!matchCategory && !matchStatus) continue;
                }

                if (minFare.HasValue && r.EstimatedFare.Amount < minFare.Value) continue;
                if (maxFare.HasValue && r.EstimatedFare.Amount > maxFare.Value) continue;

                results.Add(r);
            }
            return results;
        }

        // STAGE 2 ALGORİTMASI: Geçmiş loglar üzerinden iteratif toplam & aylık özet
        public Money CalculateTotalCompletedRevenueIterative()
        {
            Money total = new Money(0);
            foreach (var log in _logs)
            {
                if (log.OperationType == "COMPLETE_RIDE")
                {
                    total = total + log.Amount;
                }
            }
            return total;
        }

        public Dictionary<string, decimal> GetMonthlySummary()
        {
            var monthly = new Dictionary<string, decimal>();
            foreach (var log in _logs)
            {
                if (log.OperationType != "COMPLETE_RIDE") continue;
                string key = log.Timestamp.ToString("yyyy-MM");
                if (!monthly.ContainsKey(key)) monthly[key] = 0m;
                monthly[key] += log.Amount.Amount;
            }
            return monthly;
        }

        // STAGE 3 ALGORİTMASI: Parametreli Anomali Tespiti (Sihirli sayı yok, false positive açıklamalı)
        /// <summary>
        /// Belirtilen sürede yüksek iptal sayısını veya ortalamanın çok üzerindeki tutarları tespit eder.
        /// False Positive Notu: Havalimanı/şehirlerarası uzun yolculuklar veya kötü hava koşullarında toplu iptaller
        /// dolandırıcılık olmadan da uyarı üretebilir.
        /// </summary>
        public List<string> DetectAnomalies(int maxCancellationsPerPassenger = 3, decimal outlierMultiplier = 2.5m)
        {
            var alerts = new List<string>();

            // Kural 1: Yüksek iptal sıklığı
            var cancelGroups = _requests
                .Where(r => r.Status == RideStatus.Cancelled)
                .GroupBy(r => r.Requester.PassengerId);

            foreach (var g in cancelGroups)
            {
                if (g.Count() >= maxCancellationsPerPassenger)
                    alerts.Add($"[ANOMALY-CANCEL] Yolcu {g.Key} toplam {g.Count()} iptal gerçekleştirdi (Eşik: {maxCancellationsPerPassenger}).");
            }

            // Kural 2: Ortalama ücretin outlierMultiplier katını aşan uç değerler
            if (_requests.Count > 0)
            {
                decimal avgFare = _requests.Average(r => r.EstimatedFare.Amount);
                decimal threshold = avgFare * outlierMultiplier;

                foreach (var r in _requests.Where(r => r.EstimatedFare.Amount > threshold && avgFare > 0))
                {
                    alerts.Add($"[ANOMALY-OUTLIER] {r.RequestId} tutarı ({r.EstimatedFare}) ortalamanın ({avgFare:F2}) {outlierMultiplier}x katını aştı.");
                }
            }

            return alerts;
        }

        // STAGE 3 ALGORİTMASI: Analitik Çıktılar
        public AnalyticsSummary GetAnalytics()
        {
            var completed = _requests.Where(r => r.Status == RideStatus.Completed).ToList();
            double avgTripMinutes = completed.Count > 0 ? Math.Round(completed.Average(r => r.EstimatedMinutes), 2) : 0;
            double satisfactionIndex = completed.Count > 0 ? Math.Round(completed.Average(r => r.RideRating ?? 5.0), 2) : 0;

            var topCategory = _requests
                .GroupBy(r => r.RideCategory)
                .OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key} ({g.Count()})")
                .FirstOrDefault() ?? "N/A";

            return new AnalyticsSummary(
                TotalRequests: _requests.Count,
                CompletedCount: completed.Count,
                TotalRevenue: CalculateTotalCompletedRevenueIterative(),
                AverageTripMinutes: avgTripMinutes,
                SatisfactionIndex: satisfactionIndex,
                MostActiveCategory: topCategory
            );
        }

        public void LoadInitialState(IEnumerable<Driver> drivers, IEnumerable<Passenger> passengers, IEnumerable<RideRequest> requests, IEnumerable<OperationLog> logs)
        {
            _drivers.Clear(); _drivers.AddRange(drivers);
            _passengers.Clear(); _passengers.AddRange(passengers);
            _requests.Clear(); _requests.AddRange(requests);
            _logs.Clear(); _logs.AddRange(logs);
        }

        private RideRequest GetRequestById(string requestId) =>
            _requests.FirstOrDefault(r => r.RequestId.Equals(requestId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Yolculuk bulunamadı: {requestId}");

        private void AddLog(string opType, string entityId, Money amount, string state) =>
            _logs.Add(new OperationLog(DateTime.Now, opType, entityId, amount, state));
    }

    public record AnalyticsSummary(
        int TotalRequests,
        int CompletedCount,
        Money TotalRevenue,
        double AverageTripMinutes,
        double SatisfactionIndex,
        string MostActiveCategory
    );
}
