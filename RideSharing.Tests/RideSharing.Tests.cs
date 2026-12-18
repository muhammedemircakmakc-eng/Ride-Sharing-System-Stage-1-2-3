using System;
using System.IO;
using RideSharing.Application.Services;
using RideSharing.Domain.Entities;
using RideSharing.Domain.Exceptions;
using RideSharing.Domain.Interfaces;
using RideSharing.Domain.ValueObjects;
using RideSharing.Infrastructure.Persistence;
using Xunit;

namespace RideSharing.Tests
{
    // Test Double (Stub): Sabit tarife döndürerek dış dosya bağımlılığını izole eder
    public class StubRateProvider : IRateProvider
    {
        public TariffRates GetRates() => new(10.0m, 2.0m, "Stub Tariff");
    }

    public class RideSharingTests
    {
        private RideService CreateTestService()
        {
            var service = new RideService(new StubRateProvider());
            var v1 = new Vehicle("V01", "Corolla", "34ABC01", 4);
            var v2 = new Vehicle("V02", "Civic", "34XYZ02", 4);
            service.RegisterDriver(new Driver("D01", "Ahmet", "555111", v1, new Location("A", 0, 0)));
            service.RegisterDriver(new Driver("D02", "Mehmet", "555222", v2, new Location("B", 10, 10)));
            service.RegisterPassenger(new Passenger("P01", "Ayşe", "532111", 4.9));
            return service;
        }

        [Fact] // 1. Value Object Matematiği & Immutability
        public void Money_Addition_ReturnsNewInstance_WithoutMutatingOriginals()
        {
            // Arrange
            var m1 = new Money(50m, "TRY");
            var m2 = new Money(25.5m, "TRY");

            // Act
            var total = m1 + m2;

            // Assert
            Assert.Equal(new Money(75.5m, "TRY"), total);
            Assert.Equal(50m, m1.Amount);
            Assert.Equal(25.5m, m2.Amount);
        }

        [Theory] // 2. Boundary Value Analysis (EP & BVA)
        [InlineData(-0.01)]
        [InlineData(-100.0)]
        public void Money_NegativeAmount_ThrowsInvalidFareException(decimal invalidAmount)
        {
            Assert.Throws<InvalidFareException>(() => new Money(invalidAmount));
        }

        [Fact] // 3. Uyumsuz Para Birimi Kontrolü
        public void Money_IncompatibleCurrency_ThrowsInvalidOperationException()
        {
            var tryMoney = new Money(100m, "TRY");
            var usdMoney = new Money(10m, "USD");
            Assert.Throws<InvalidOperationException>(() => _ = tryMoney + usdMoney);
        }

        [Fact] // 4. En Yakın Sürücü Bulma Algoritması
        public void FindNearestAvailableDriver_ReturnsClosestDriver()
        {
            var service = CreateTestService();
            var pickup = new Location("Esenyurt", 1, 1);

            var nearest = service.FindNearestAvailableDriver(pickup);

            Assert.NotNull(nearest);
            Assert.Equal("D01", nearest!.DriverId);
        }

        [Fact] // 5. State-Based Testing: Geçerli Yaşam Döngüsü ve Hatalı Geçiş
        public void RideRequest_Lifecycle_TransitionsAndRejectsIllegalState()
        {
            var service = CreateTestService();
            var p = service.Passengers[0];
            var req = service.CreateRideRequest(p, new Location("A", 0, 0), new Location("B", 3, 4));

            // Pending durumdayken doğrudan tamamlanamaz
            Assert.Throws<InvalidRideStateException>(() => req.CompleteRide());

            service.AssignNearestDriver(req.RequestId);
            Assert.Equal(RideStatus.Assigned, req.Status);

            req.StartRide();
            Assert.Equal(RideStatus.InProgress, req.Status);

            service.CompleteRide(req.RequestId, 4.8);
            Assert.Equal(RideStatus.Completed, req.Status);
        }

        [Fact] // 6. Polymorphism Testi: Standard, VIP ve Shared farklı ücret üretir
        public void PolymorphicRides_CalculateDifferentFaresForSameRoute()
        {
            var p = new Passenger("P01", "Ayşe", "532111");
            var from = new Location("A", 0, 0);
            var to = new Location("B", 6, 8); // 10 km

            RideRequest standard = new StandardRideRequest("R1", p, from, to);
            RideRequest vip = new VipRideRequest("R2", p, from, to);
            RideRequest shared = new SharedRideRequest("R3", p, from, to);

            var fStd = standard.CalculateFare(10m, 2m);
            var fVip = vip.CalculateFare(10m, 2m);
            var fShd = shared.CalculateFare(10m, 2m);

            Assert.True(fShd.Amount < fStd.Amount && fStd.Amount < fVip.Amount);
        }

        [Fact] // 7. Çok Boyutlu Arama & Boş Sonuç Senaryosu
        public void SearchRequests_ReturnsEmptyList_WhenNoRecordMatches()
        {
            var service = CreateTestService();
            service.CreateRideRequest(service.Passengers[0], new Location("A", 0, 0), new Location("B", 3, 4), "Standard");

            var results = service.SearchRequests(categoryOrStatus: "VIP", minFare: 5000m);

            Assert.Empty(results);
        }

        [Fact] // 8. İteratif Gelir Hesaplama
        public void CalculateTotalRevenueIterative_SumsOnlyCompletedRides()
        {
            var service = CreateTestService();
            var p = service.Passengers[0];
            var r1 = service.CreateRideRequest(p, new Location("A", 0, 0), new Location("B", 3, 4));
            var r2 = service.CreateRideRequest(p, new Location("A", 0, 0), new Location("C", 6, 8));

            service.AssignNearestDriver(r1.RequestId);
            service.CompleteRide(r1.RequestId);

            service.AssignNearestDriver(r2.RequestId);
            service.CancelRide(r2.RequestId);

            Assert.Equal(r1.EstimatedFare, service.CalculateTotalCompletedRevenueIterative());
        }

        [Fact] // 9. Stage 3 Öncelikli (Priority + Greedy) Eşleştirme
        public void OptimizeAndAllocate_PrioritizesVipOverStandard()
        {
            var service = CreateTestService();
            // Tek sürücü müsait kalsın
            service.Drivers[1].UpdateAvailability(false);

            var p = service.Passengers[0];
            var stdReq = service.CreateRideRequest(p, new Location("A", 0, 0), new Location("B", 2, 2), "Standard");
            var vipReq = service.CreateRideRequest(p, new Location("A", 0, 0), new Location("C", 2, 2), "VIP");

            int matched = service.OptimizeAndAllocatePendingRides();

            Assert.Equal(1, matched);
            Assert.Equal(RideStatus.Assigned, vipReq.Status);
            Assert.Equal(RideStatus.Pending, stdReq.Status);
        }

        [Fact] // 10. JSON Persistence Round-Trip (Kaydet ve Geri Yükle)
        public void JsonRepository_SaveAndLoad_PreservesState()
        {
            string tempFile = Path.GetTempFileName();
            try
            {
                var service1 = CreateTestService();
                var r1 = service1.CreateRideRequest(service1.Passengers[0], new Location("A", 0, 0), new Location("B", 3, 4), "VIP");
                service1.AssignNearestDriver(r1.RequestId);
                service1.CompleteRide(r1.RequestId, 5.0);

                var repo = new JsonRideRepository(tempFile);
                repo.Save(service1);

                var service2 = new RideService(new StubRateProvider());
                bool loaded = repo.LoadInto(service2);

                Assert.True(loaded);
                Assert.Single(service2.Requests);
                Assert.Equal(RideStatus.Completed, service2.Requests[0].Status);
                Assert.Equal(r1.EstimatedFare, service2.Requests[0].EstimatedFare);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
    }
}