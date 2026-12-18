using System;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Domain.Entities
{
    public class Driver
    {
        public string DriverId { get; }
        public string Name { get; }
        public string Phone { get; }
        public bool IsAvailable { get; private set; }
        public Vehicle AssignedVehicle { get; }
        public Location CurrentLocation { get; private set; }
        public double Rating { get; private set; }

        public Driver(string driverId, string name, string phone, Vehicle assignedVehicle, Location? location = null, double rating = 5.0)
        {
            if (string.IsNullOrWhiteSpace(driverId)) throw new ArgumentException("DriverId boş olamaz.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Sürücü adı boş olamaz.");
            if (assignedVehicle is null) throw new ArgumentNullException(nameof(assignedVehicle));
            if (rating < 1.0 || rating > 5.0) throw new ArgumentOutOfRangeException(nameof(rating), "Puan 1.0 - 5.0 arasında olmalıdır.");

            DriverId = driverId.Trim();
            Name = name.Trim();
            Phone = phone?.Trim() ?? string.Empty;
            AssignedVehicle = assignedVehicle;
            CurrentLocation = location ?? new Location("Merkez", 0, 0);
            IsAvailable = true;
            Rating = rating;
        }

        public void UpdateAvailability(bool status) => IsAvailable = status;
        public void UpdateLocation(Location newLocation) => CurrentLocation = newLocation ?? throw new ArgumentNullException(nameof(newLocation));

        public override string ToString() => $"Driver: {Name}, Available: {IsAvailable}, Location: {CurrentLocation}, Vehicle: {AssignedVehicle}";
    }
}