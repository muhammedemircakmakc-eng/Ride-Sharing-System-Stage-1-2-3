using System;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Domain.Entities
{
    public class Vehicle
    {
        public string VehicleId { get; }
        public string Model { get; }
        public string LicensePlate { get; }
        public int SeatCapacity { get; }

        public Vehicle(string vehicleId, string model, string licensePlate, int seatCapacity)
        {
            if (string.IsNullOrWhiteSpace(vehicleId)) throw new ArgumentException("VehicleId boş olamaz.");
            if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model boş olamaz.");
            if (string.IsNullOrWhiteSpace(licensePlate)) throw new ArgumentException("Plaka boş olamaz.");
            if (seatCapacity <= 0) throw new ArgumentException("Koltuk kapasitesi pozitif olmalıdır.");

            VehicleId = vehicleId.Trim();
            Model = model.Trim();
            LicensePlate = licensePlate.Trim().ToUpperInvariant();
            SeatCapacity = seatCapacity;
        }

        public override string ToString() => $"{Model} (Plate: {LicensePlate}, Seats: {SeatCapacity})";
    }
}