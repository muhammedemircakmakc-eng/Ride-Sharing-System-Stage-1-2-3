using System;

namespace RideSharing.Domain.ValueObjects
{
    public sealed class Location : IEquatable<Location>
    {
        public string Name { get; }
        public double X { get; }
        public double Y { get; }

        public Location(string name, double x, double y)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Konum adı boş olamaz.");
            Name = name.Trim();
            X = x;
            Y = y;
        }

        // Öklid mesafesi (km simülasyonu)
        public double DistanceTo(Location other)
        {
            if (other is null) throw new ArgumentNullException(nameof(other));
            double dx = X - other.X;
            double dy = Y - other.Y;
            return Math.Round(Math.Sqrt(dx * dx + dy * dy), 2);
        }

        public bool Equals(Location? other) =>
            other is not null && Name == other.Name && X == other.X && Y == other.Y;

        public override bool Equals(object? obj) => Equals(obj as Location);
        public override int GetHashCode() => HashCode.Combine(Name, X, Y);
        public override string ToString() => $"{Name} ({X}, {Y})";
    }
}