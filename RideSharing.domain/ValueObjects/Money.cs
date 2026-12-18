using System;
using RideSharing.Domain.Exceptions;

namespace RideSharing.Domain.ValueObjects
{
    public sealed class Money : IEquatable<Money>
    {
        public decimal Amount { get; }
        public string Currency { get; }

        public Money(decimal amount, string currency = "TRY")
        {
            if (amount < 0)
                throw new InvalidFareException("Tutar negatif olamaz.");
            if (string.IsNullOrWhiteSpace(currency))
                throw new InvalidFareException("Para birimi boş olamaz.");

            Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
            Currency = currency.Trim().ToUpperInvariant();
        }

        private static void EnsureSameCurrency(Money a, Money b)
        {
            if (a is null || b is null)
                throw new ArgumentNullException("Money nesnesi null olamaz.");
            if (a.Currency != b.Currency)
                throw new InvalidOperationException($"Uyumsuz para birimleri: {a.Currency} ve {b.Currency}");
        }

        public static Money operator +(Money a, Money b)
        {
            EnsureSameCurrency(a, b);
            return new Money(a.Amount + b.Amount, a.Currency);
        }

        public static Money operator -(Money a, Money b)
        {
            EnsureSameCurrency(a, b);
            if (a.Amount < b.Amount)
                throw new InvalidFareException("Çıkarma işlemi sonucu negatif tutar oluşamaz.");
            return new Money(a.Amount - b.Amount, a.Currency);
        }

        public static bool operator ==(Money? left, Money? right) => Equals(left, right);
        public static bool operator !=(Money? left, Money? right) => !Equals(left, right);

        public bool Equals(Money? other) =>
            other is not null && Amount == other.Amount && Currency == other.Currency;

        public override bool Equals(object? obj) => Equals(obj as Money);
        public override int GetHashCode() => HashCode.Combine(Amount, Currency);
        public override string ToString() => $"{Amount:F2} {Currency}";
    }
}