using System;

namespace RideSharing.Domain.Entities
{
    public class Passenger
    {
        public string PassengerId { get; }
        public string Name { get; }
        public string Phone { get; }
        public double Rating { get; private set; }

        public Passenger(string passengerId, string name, string phone, double rating = 5.0)
        {
            if (string.IsNullOrWhiteSpace(passengerId)) throw new ArgumentException("PassengerId boş olamaz.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Yolcu adı boş olamaz.");
            if (rating < 1.0 || rating > 5.0) throw new ArgumentOutOfRangeException(nameof(rating), "Puan 1.0 - 5.0 arasında olmalıdır.");

            PassengerId = passengerId.Trim();
            Name = name.Trim();
            Phone = phone?.Trim() ?? string.Empty;
            Rating = rating;
        }

        public void UpdateRating(double newRating)
        {
            if (newRating < 1.0 || newRating > 5.0)
                throw new ArgumentOutOfRangeException(nameof(newRating));
            Rating = Math.Round((Rating + newRating) / 2.0, 2);
        }

        public override string ToString() => $"Passenger: {Name} (Rating: {Rating})";
    }
}