using System;
using RideSharing.Domain.Exceptions;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Domain.Entities
{
    public enum RideStatus
    {
        Pending,
        Assigned,
        InProgress,
        Completed,
        Cancelled
    }

    // Soyut temel sınıf: ortak durum yönetimi ve sözleşme
    public abstract class RideRequest
    {
        public string RequestId { get; }
        public Passenger Requester { get; }
        public Driver? AssignedDriver { get; private set; }
        public Location PickupLocation { get; }
        public Location DropoffLocation { get; }
        public DateTime RequestTime { get; }
        public RideStatus Status { get; private set; }
        public double DistanceKm { get; }
        public int EstimatedMinutes { get; }
        public Money EstimatedFare { get; protected set; }
        public double? RideRating { get; private set; }

        public abstract string RideCategory { get; }
        public abstract int PriorityWeight { get; }

        protected RideRequest(string requestId, Passenger requester, Location pickup, Location dropoff, DateTime? requestTime = null)
        {
            if (string.IsNullOrWhiteSpace(requestId)) throw new ArgumentException("RequestId boş olamaz.");
            Requester = requester ?? throw new ArgumentNullException(nameof(requester));
            PickupLocation = pickup ?? throw new ArgumentNullException(nameof(pickup));
            DropoffLocation = dropoff ?? throw new ArgumentNullException(nameof(dropoff));

            RequestId = requestId.Trim();
            RequestTime = requestTime ?? DateTime.Now;
            Status = RideStatus.Pending;
            DistanceKm = Math.Max(1.0, PickupLocation.DistanceTo(DropoffLocation));
            EstimatedMinutes = (int)Math.Ceiling(DistanceKm * 2.5);
            EstimatedFare = new Money(0);
        }

        // Polimorfik ücret hesaplama metodu
        public abstract Money CalculateFare(decimal baseRatePerKm, decimal perMinuteRate);

        public void AssignDriver(Driver driver)
        {
            if (Status != RideStatus.Pending)
                throw new InvalidRideStateException($"Sadece Pending durumundaki talebe sürücü atanabilir. Mevcut durum: {Status}");
            if (driver is null || !driver.IsAvailable)
                throw new DriverUnavailableException("Seçilen sürücü müsait değil.");

            AssignedDriver = driver;
            driver.UpdateAvailability(false);
            Status = RideStatus.Assigned;
        }

        public void StartRide()
        {
            if (Status != RideStatus.Assigned)
                throw new InvalidRideStateException($"Sadece Assigned durumundaki yolculuk başlatılabilir. Mevcut durum: {Status}");
            Status = RideStatus.InProgress;
        }

        public void CompleteRide(double passengerGivenRating = 5.0)
        {
            if (Status != RideStatus.InProgress && Status != RideStatus.Assigned)
                throw new InvalidRideStateException($"Bu durumdaki yolculuk tamamlanamaz: {Status}");
            if (passengerGivenRating < 1.0 || passengerGivenRating > 5.0)
                throw new ArgumentOutOfRangeException(nameof(passengerGivenRating));

            Status = RideStatus.Completed;
            RideRating = passengerGivenRating;

            if (AssignedDriver is not null)
            {
                AssignedDriver.UpdateLocation(DropoffLocation);
                AssignedDriver.UpdateAvailability(true);
            }
        }

        public void CancelRide()
        {
            if (Status == RideStatus.Completed || Status == RideStatus.Cancelled)
                throw new InvalidRideStateException($"Tamamlanmış veya iptal edilmiş yolculuk tekrar iptal edilemez: {Status}");

            Status = RideStatus.Cancelled;
            if (AssignedDriver is not null)
            {
                AssignedDriver.UpdateAvailability(true);
            }
        }

        // Persistence için geri yükleme yardımcısı
        public void RestoreState(RideStatus status, Driver? driver, Money fare, double? rating)
        {
            Status = status;
            AssignedDriver = driver;
            EstimatedFare = fare;
            RideRating = rating;
        }

        public override string ToString() =>
            $"[{RideCategory}] {RequestId}: {Requester.Name} | {PickupLocation.Name} -> {DropoffLocation.Name} | {DistanceKm} km | {EstimatedFare} | [{Status}]";
    }

    // Alt Sınıf 1: Standart Yolculuk
    public class StandardRideRequest : RideRequest
    {
        public override string RideCategory => "Standard";
        public override int PriorityWeight => 1;

        public StandardRideRequest(string requestId, Passenger requester, Location pickup, Location dropoff, DateTime? requestTime = null)
            : base(requestId, requester, pickup, dropoff, requestTime) { }

        public override Money CalculateFare(decimal baseRatePerKm, decimal perMinuteRate)
        {
            decimal openingFee = 25.0m;
            decimal total = openingFee + ((decimal)DistanceKm * baseRatePerKm) + (EstimatedMinutes * perMinuteRate);
            EstimatedFare = new Money(total);
            return EstimatedFare;
        }
    }

    // Alt Sınıf 2: VIP / Priority Yolculuk (%40 çarpan + öncelikli eşleşme)
    public class VipRideRequest : RideRequest
    {
        public override string RideCategory => "VIP";
        public override int PriorityWeight => 3;

        public VipRideRequest(string requestId, Passenger requester, Location pickup, Location dropoff, DateTime? requestTime = null)
            : base(requestId, requester, pickup, dropoff, requestTime) { }

        public override Money CalculateFare(decimal baseRatePerKm, decimal perMinuteRate)
        {
            decimal openingFee = 50.0m;
            decimal raw = openingFee + ((decimal)DistanceKm * baseRatePerKm) + (EstimatedMinutes * perMinuteRate);
            EstimatedFare = new Money(raw * 1.40m);
            return EstimatedFare;
        }
    }

    // Alt Sınıf 3: Paylaşımlı / Ekonomik Yolculuk (%20 indirim)
    public class SharedRideRequest : RideRequest
    {
        public override string RideCategory => "Shared";
        public override int PriorityWeight => 0;

        public SharedRideRequest(string requestId, Passenger requester, Location pickup, Location dropoff, DateTime? requestTime = null)
            : base(requestId, requester, pickup, dropoff, requestTime) { }

        public override Money CalculateFare(decimal baseRatePerKm, decimal perMinuteRate)
        {
            decimal openingFee = 15.0m;
            decimal raw = openingFee + ((decimal)DistanceKm * baseRatePerKm) + (EstimatedMinutes * perMinuteRate);
            EstimatedFare = new Money(raw * 0.80m);
            return EstimatedFare;
        }
    }
}