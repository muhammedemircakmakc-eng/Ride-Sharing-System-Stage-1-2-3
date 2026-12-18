using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using RideSharing.Application.Services;
using RideSharing.Domain.Entities;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Infrastructure.Persistence
{
    public class JsonRideRepository
    {
        private readonly string _storagePath;

        public JsonRideRepository(string storagePath)
        {
            _storagePath = storagePath;
        }

        public void Save(RideService service)
        {
            var payload = new Dictionary<string, object>
            {
                ["drivers"] = service.Drivers.Select(d => new Dictionary<string, object>
                {
                    ["driverId"] = d.DriverId,
                    ["name"] = d.Name,
                    ["phone"] = d.Phone,
                    ["isAvailable"] = d.IsAvailable,
                    ["rating"] = d.Rating,
                    ["locName"] = d.CurrentLocation.Name,
                    ["locX"] = d.CurrentLocation.X,
                    ["locY"] = d.CurrentLocation.Y,
                    ["vehicleId"] = d.AssignedVehicle.VehicleId,
                    ["model"] = d.AssignedVehicle.Model,
                    ["plate"] = d.AssignedVehicle.LicensePlate,
                    ["seats"] = d.AssignedVehicle.SeatCapacity
                }).ToList(),

                ["passengers"] = service.Passengers.Select(p => new Dictionary<string, object>
                {
                    ["passengerId"] = p.PassengerId,
                    ["name"] = p.Name,
                    ["phone"] = p.Phone,
                    ["rating"] = p.Rating
                }).ToList(),

                ["requests"] = service.Requests.Select(r => new Dictionary<string, object?>
                {
                    ["requestId"] = r.RequestId,
                    ["category"] = r.RideCategory,
                    ["passengerId"] = r.Requester.PassengerId,
                    ["driverId"] = r.AssignedDriver?.DriverId,
                    ["pickupName"] = r.PickupLocation.Name,
                    ["pickupX"] = r.PickupLocation.X,
                    ["pickupY"] = r.PickupLocation.Y,
                    ["dropoffName"] = r.DropoffLocation.Name,
                    ["dropoffX"] = r.DropoffLocation.X,
                    ["dropoffY"] = r.DropoffLocation.Y,
                    ["requestTime"] = r.RequestTime.ToString("O"),
                    ["status"] = r.Status.ToString(),
                    ["fareAmount"] = r.EstimatedFare.Amount.ToString(CultureInfo.InvariantCulture),
                    ["fareCurrency"] = r.EstimatedFare.Currency,
                    ["rideRating"] = r.RideRating
                }).ToList(),

                ["logs"] = service.Logs.Select(l => new Dictionary<string, object>
                {
                    ["timestamp"] = l.Timestamp.ToString("O"),
                    ["operationType"] = l.OperationType,
                    ["entityId"] = l.EntityId,
                    ["amount"] = l.Amount.Amount.ToString(CultureInfo.InvariantCulture),
                    ["currency"] = l.Amount.Currency,
                    ["resultingState"] = l.ResultingState
                }).ToList()
            };

            string? dir = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(_storagePath, JsonSerializer.Serialize(payload, options));
        }

        public bool LoadInto(RideService service)
        {
            if (!File.Exists(_storagePath)) return false;

            try
            {
                string json = File.ReadAllText(_storagePath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var drivers = new List<Driver>();
                foreach (var d in root.GetProperty("drivers").EnumerateArray())
                {
                    var v = new Vehicle(
                        d.GetProperty("vehicleId").GetString()!,
                        d.GetProperty("model").GetString()!,
                        d.GetProperty("plate").GetString()!,
                        d.GetProperty("seats").GetInt32());
                    var loc = new Location(
                        d.GetProperty("locName").GetString()!,
                        d.GetProperty("locX").GetDouble(),
                        d.GetProperty("locY").GetDouble());
                    var drv = new Driver(
                        d.GetProperty("driverId").GetString()!,
                        d.GetProperty("name").GetString()!,
                        d.GetProperty("phone").GetString()!,
                        v, loc, d.GetProperty("rating").GetDouble());
                    drv.UpdateAvailability(d.GetProperty("isAvailable").GetBoolean());
                    drivers.Add(drv);
                }

                var passengers = new List<Passenger>();
                foreach (var p in root.GetProperty("passengers").EnumerateArray())
                {
                    passengers.Add(new Passenger(
                        p.GetProperty("passengerId").GetString()!,
                        p.GetProperty("name").GetString()!,
                        p.GetProperty("phone").GetString()!,
                        p.GetProperty("rating").GetDouble()));
                }

                var requests = new List<RideRequest>();
                foreach (var r in root.GetProperty("requests").EnumerateArray())
                {
                    string reqId = r.GetProperty("requestId").GetString()!;
                    string cat = r.GetProperty("category").GetString()!;
                    string pId = r.GetProperty("passengerId").GetString()!;
                    string? dId = r.GetProperty("driverId").GetString();

                    var passenger = passengers.First(x => x.PassengerId == pId);
                    var driver = dId is null ? null : drivers.FirstOrDefault(x => x.DriverId == dId);
                    var pickup = new Location(r.GetProperty("pickupName").GetString()!, r.GetProperty("pickupX").GetDouble(), r.GetProperty("pickupY").GetDouble());
                    var dropoff = new Location(r.GetProperty("dropoffName").GetString()!, r.GetProperty("dropoffX").GetDouble(), r.GetProperty("dropoffY").GetDouble());
                    DateTime reqTime = DateTime.Parse(r.GetProperty("requestTime").GetString()!, null, DateTimeStyles.RoundtripKind);

                    RideRequest req = cat switch
                    {
                        "VIP" => new VipRideRequest(reqId, passenger, pickup, dropoff, reqTime),
                        "Shared" => new SharedRideRequest(reqId, passenger, pickup, dropoff, reqTime),
                        _ => new StandardRideRequest(reqId, passenger, pickup, dropoff, reqTime)
                    };

                    var status = Enum.Parse<RideStatus>(r.GetProperty("status").GetString()!);
                    var fare = new Money(
                        decimal.Parse(r.GetProperty("fareAmount").GetString()!, CultureInfo.InvariantCulture),
                        r.GetProperty("fareCurrency").GetString()!);
                    double? rideRating = r.GetProperty("rideRating").ValueKind == JsonValueKind.Null ? null : r.GetProperty("rideRating").GetDouble();

                    req.RestoreState(status, driver, fare, rideRating);
                    requests.Add(req);
                }

                var logs = new List<OperationLog>();
                foreach (var l in root.GetProperty("logs").EnumerateArray())
                {
                    logs.Add(new OperationLog(
                        DateTime.Parse(l.GetProperty("timestamp").GetString()!, null, DateTimeStyles.RoundtripKind),
                        l.GetProperty("operationType").GetString()!,
                        l.GetProperty("entityId").GetString()!,
                        new Money(decimal.Parse(l.GetProperty("amount").GetString()!, CultureInfo.InvariantCulture), l.GetProperty("currency").GetString()!),
                        l.GetProperty("resultingState").GetString()!));
                }

                service.LoadInitialState(drivers, passengers, requests, logs);
                return true;
            }
            catch
            {
                // Bozuk dosya durumunda çökme yerine false döner
                return false;
            }
        }
    }
}